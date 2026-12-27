import { expect, test } from "bun:test";
import {
  parseCaptureDetail,
  parseCapturePage,
  captureDeadline,
  captureTurns,
  captureSessions,
} from "../../src/features/activity/capture-api";
import { httpClient } from "../../src/lib/http-client";

const result = {
  status: "noneAccepted",
  createdCount: 0,
  reusedCount: 0,
  candidates: [{ index: 0, outcome: "skipped", reason: "conflict" }],
};
test("retained conclusions do not require an active session or receipt", () => {
  const history = parseCaptureDetail({ state: "final", result });
  expect(history.result?.candidates[0].reason).toBe("conflict");
  expect(history.sessionRef).toBeUndefined();
  expect(history.turn).toBeUndefined();
  expect(
    parseCaptureDetail({ state: "unavailable", result, sessionRef: "old" })
      .result,
  ).toBeUndefined();
  expect(
    parseCaptureDetail({ state: "disabled", result, sessionRef: "old" })
      .sessionRef,
  ).toBeUndefined();
  expect(() =>
    parseCaptureDetail({
      state: "final",
      result: { ...result, candidates: [{ index: 1 }] },
    }),
  ).toThrow();
});
const disabled = {
  asOf: "2026-12-24T12:01:00Z",
  enabled: false,
  currentDay: "2026-12-24",
  retentionHours: 24,
};
test("closing the feature drops stale session data", () => {
  const response = parseCapturePage(
    { ...disabled, data: { items: ["private"] } },
    (v) => v,
  );
  expect(response.data).toBeUndefined();
});
test("only filters use the URL, navigation references remain in a management POST", async () => {
  const adapter = httpClient.defaults.adapter;
  try {
    const signal = new AbortController().signal;
    httpClient.defaults.adapter = async (config) => {
      if (config.method === "post") {
        expect(config.url).toBe("/activity/capture-sessions/turns");
        expect(config.headers.get("X-ContextDepot-Management")).toBe("web");
        expect(JSON.parse(config.data)).toEqual({
          sessionRef: "session",
          focusTurnRef: "turn",
          page: 1,
          pageSize: 12,
        });
      } else {
        expect(config.params.result).toBe("noCreated");
        expect(config.params.toDay).toBe("2026-12-25");
      }
      return {
        status: 200,
        statusText: "OK",
        data: disabled,
        headers: {},
        config,
      };
    };
    await captureTurns("session", "turn", 1, 12, signal);
    await captureSessions(
      {
        page: 1,
        pageSize: 12,
        result: "noCreated",
        dates: { fromDay: "2026-12-24", toDay: "2026-12-25" },
      },
      signal,
    );
  } finally {
    httpClient.defaults.adapter = adapter;
  }
});

test("routing progress is retained for a linked turn", () => {
  const detail = parseCaptureDetail({
    state: "linked",
    result,
    turn: {
      result,
      routingState: "promoted",
      receivedAt: disabled.asOf,
      phases: ["user", "assistant"],
      matched: false,
      turnRef: "opaque",
    },
  });
  expect(detail.turn?.routingState).toBe("promoted");
});

test("late expansion and time in transit do not restart a turn's lifetime", () => {
  const asOf = "2026-12-24T12:00:00Z";
  const until = "2026-12-24T12:00:02Z";
  const turn = {
    receivedAt: asOf,
    turnRef: "short",
    matched: true,
    phases: ["user", "assistant"],
    result,
    timeline: { source: "codex", steps: [], until },
  };
  const startedAt = 1000;
  const parsed = parseCaptureDetail(
    { asOf, state: "linked", turn, result },
    startedAt,
  );
  expect(parsed.turn?.timeline?.deadline).toBe(3000);
  expect(captureDeadline(startedAt, until, asOf)).toBe(startedAt);
  expect(() => parseCaptureDetail({ state: "linked", turn, result })).toThrow();
});
