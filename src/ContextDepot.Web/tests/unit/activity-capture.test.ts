import { expect, test } from "bun:test";
import {
  parseCaptureDetail,
  parseCapturePage,
  captureDeadline,
  captureTurns,
  captureSessions,
  recoverWorkspace,
  captureReview,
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

test("quality uses full-scope counts, clears disabled data and serializes repeated reasons", async () => {
  const metric = { turnCount: 2, itemCount: 3 };
  const overview = {
    turnCount: 86,
    routing: {
      eligible: 7,
      first: 1,
      current: 3,
      waiting: 4,
      finished: 2,
      recovered: 2,
    },
    sessionCount: 34,
    created: metric,
    reused: metric,
    exclusions: metric,
    failures: { turnCount: 1, sessionCount: 1 },
    reasons: [{ code: "skipped.conflict", turnCount: 8 }],
  };
  const payload = {
    ...disabled,
    qualityVersion: 1,
    matchedTurnCount: 8,
    overview,
  };
  expect(parseCapturePage(payload, (x) => x).overview).toBeUndefined();
  const adapter = httpClient.defaults.adapter;
  try {
    httpClient.defaults.adapter = async (config) => {
      const url = httpClient.getUri(config);
      expect(url).toContain(
        "reason=skipped.conflict&reason=rejected.insufficient_support",
      );
      expect(config.params.includeOverview).toBe(true);
      return {
        config,
        status: 200,
        statusText: "OK",
        headers: {},
        data: {
          ...payload,
          enabled: true,
          data: { page: 1, pageSize: 12, totalCount: 6, items: [] },
        },
      };
    };
    const data = await captureSessions(
      {
        reason: ["skipped.conflict", "rejected.insufficient_support"],
        page: 1,
        pageSize: 12,
      },
      new AbortController().signal,
    );
    expect(data.matchedTurnCount).toBe(8);
    expect(data.overview?.turnCount).toBe(86);
    expect(data.overview?.routing).toEqual(overview.routing);
    expect(data.overview?.reasons[0].count).toBe(8);
    expect(data.data?.totalCount).toBe(6);
  } finally {
    httpClient.defaults.adapter = adapter;
  }
});
test("review navigation resolves only the protected reference in a management POST", async () => {
  const adapter = httpClient.defaults.adapter;
  try {
    httpClient.defaults.adapter = async (config) => {
      expect(config.url).toBe("/contexts/reviews/resolve-capture");
      expect(config.headers.get("X-ContextDepot-Management")).toBe("web");
      expect(JSON.parse(config.data)).toEqual({ reviewRef: "opaque" });
      return {
        config,
        status: 200,
        statusText: "OK",
        headers: {},
        data: { outcome: "resolved", issueId: "destination" },
      };
    };
    const data = await captureReview(
      {
        state: "linked",
        reviewRef: "opaque",
        deadline: undefined,
        indices: [],
        status: "open",
        remind: undefined,
        requestRef: undefined,
        requestId: undefined,
      },
      new AbortController().signal,
    );
    expect(data.issueId).toBe("destination");
  } finally {
    httpClient.defaults.adapter = adapter;
  }
});

test("context turns never inherit highlighted reasons from partial matches", () => {
  const turn = parseCaptureDetail({
    state: "linked",
    result,
    turn: {
      result,
      turnRef: "context",
      receivedAt: "2026-11-29T09:00:00Z",
      phases: ["user"],
      matched: false,
      matchedReasons: ["skipped.conflict"],
      matchedCandidateIndices: [0],
    },
  }).turn;
  expect(turn?.matchedReasons).toEqual([]);
  expect(turn?.matchedCandidateIndices).toEqual([]);
});

test("a submission receipt can shorten the review lifetime without relying on client clock alignment", async () => {
  const adapter = httpClient.defaults.adapter;
  try {
    httpClient.defaults.adapter = async (config) => ({
      config,
      status: 200,
      statusText: "OK",
      headers: {},
      data: {
        outcome: "linked",
        review: {
          state: "linked",
          reviewRef: "protected",
          status: "open",
          asOf: "2026-11-29T09:00:00Z",
          until: "2026-11-29T09:00:03Z",
        },
      },
    });
    const before = Date.now();
    const result = await captureReview(
      {
        state: "eligible",
        requestId: "confirmed",
        requestRef: "request",
        indices: [1],
        status: undefined,
        reviewRef: undefined,
        remind: undefined,
        deadline: undefined,
      },
      new AbortController().signal,
    );
    expect(result.review?.deadline).toBeGreaterThanOrEqual(before + 3000);
    expect(result.review?.deadline).toBeLessThanOrEqual(Date.now() + 3000);
  } finally {
    httpClient.defaults.adapter = adapter;
  }
});

test("workspace confirmation keeps protected references out of URLs and ignores unexpected payload fields", async () => {
  const adapter = httpClient.defaults.adapter;
  const signal = new AbortController().signal;
  try {
    httpClient.defaults.adapter = async (config) => {
      expect(config.url).toBe("/activity/capture-sessions/turn/workspace");
      expect(config.headers.get("X-ContextDepot-Management")).toBe("web");
      const data = JSON.parse(config.data);
      expect(data.turnRef).toBe("private");
      return {
        config,
        status: 200,
        statusText: "OK",
        headers: {},
        data:
          data.action === "inspect"
            ? {
                status: "waiting",
                confirmation: "token",
                until: "2026-12-28T23:00:00Z",
                ticketUntil: "2026-12-28T22:00:00Z",
                asOf: "2026-12-28T21:58:00Z",
                choices: { example: "memory" },
                topic: "CD · 日志",
                suggestedWorkspaceId: "example",
                ambiguous: false,
                canRetry: false,
                raw: "never",
              }
            : { status: "accepted" },
      };
    };
    const start = Date.now();
    const ticket = await recoverWorkspace("private", signal);
    expect(ticket?.deadline).toBeGreaterThanOrEqual(start + 120000);
    expect(ticket?.deadline).toBeLessThanOrEqual(Date.now() + 120000);
    expect(ticket?.choices).toEqual([{ value: "example", label: "memory" }]);
    expect(ticket?.topic).toBe("CD · 日志");
    expect(ticket?.suggestedWorkspaceId).toBe("example");
    expect(ticket).not.toHaveProperty("raw");
    expect(
      await recoverWorkspace("private", signal, {
        action: "assign",
        confirmation: ticket!.confirmation,
        requestId: "request",
        workspaceId: "example",
      }),
    ).toBeNull();
  } finally {
    httpClient.defaults.adapter = adapter;
  }
});
