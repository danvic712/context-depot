import { createRoot } from "react-dom/client";
import { MemoryRouter } from "react-router";
import { ActivitySessionContext } from "../../src/features/activity/activity-session";
import Activity from "../../src/pages/activity/Activity";
import { initializeI18n } from "../../src/lib/i18n";
import { httpClient } from "../../src/lib/http-client";

const now = "2026-12-24T06:32:08Z",
  currentDay = "2026-12-24";
const key = { id: "019ae000-0000-7000-8000-000000000001", label: "Local" };
const calls = ["1234567890abcdef", "1234567890abcdee"].map((spanId, index) => ({
  traceId: "0123456789abcdef0123456789abcdef",
  spanId,
  toolName: "session_capture",
  accessKey: key,
  agentSource: "codex",
  startedAt: index ? "2026-12-23T05:10:32Z" : now,
  durationMs: 86,
  outcome: "succeeded",
  errorCategory: null,
}));
const result = {
  status: "noneAccepted",
  reason: "conflict",
  createdCount: 0,
  reusedCount: 0,
  completedAt: now,
  candidates: [{ index: 0, outcome: "skipped", reason: "conflict" }],
};
const until = new Date(Date.parse(now) + 900000).toISOString();
const timeline = {
  source: "codex",
  extractor: "capture-summary-v3",
  until,
  steps: [
    "user",
    "specified",
    "assistant",
    "extraction",
    "verification",
    "completion",
  ].map((stage, i) => ({
    stage,
    state: "done",
    at: new Date(Date.parse(now) - (5 - i) * 1000).toISOString(),
  })),
};
const turn = {
  timeline,
  receivedAt: now,
  turnRef: "turn",
  result,
  workspaceLabel: "ContextDepot",
  phases: ["user", "assistant"],
  matched: false,
};
const session = {
  sessionRef: "session",
  lastTurnAt: now,
  source: "codex",
  workspaceLabel: "ContextDepot",
  workspaceCount: 1,
  hasUnbound: false,
  turnCount: 1,
  createdCount: 0,
  reusedCount: 0,
  exclusionCount: 1,
  statusCounts: { noneAccepted: 1 },
  reason: result.reason,
};
const examples = [
  ["Vault", "pi", "created"],
  ["ThinkRail", "thinkrail", "reuseOnly"],
  ["ContextDepot", "codex", "waitingAssistant"],
  ["Vault", "codex", "failed"],
].map(([workspaceLabel, source, status], i) => {
  const receivedAt = new Date(
    Date.parse(now) - (i + 1) * 1900000,
  ).toISOString();
  const createdCount = Number(status === "created"),
    reusedCount = Number(status === "reuseOnly");
  const outcome = {
    status,
    createdCount,
    reusedCount,
    reason: status === "failed" ? "retry_exhausted" : undefined,
    completedAt:
      status === "waitingAssistant"
        ? undefined
        : new Date(Date.parse(receivedAt) + 4000).toISOString(),
  };
  return {
    summary: {
      ...session,
      sessionRef: "sample" + i,
      workspaceLabel,
      source,
      lastTurnAt: receivedAt,
      createdCount,
      reusedCount,
      exclusionCount: 0,
      statusCounts: { [status]: 1 },
      reason: outcome.reason,
    },
    round: {
      ...turn,
      timeline: {
        until,
        source,
        steps: [
          { stage: "user", state: "done", at: receivedAt },
          ...(status === "waitingAssistant"
            ? [{ stage: "waitingAssistant", state: "waiting" }]
            : [
                { stage: "assistant", state: "done", at: receivedAt },
                {
                  stage: status === "failed" ? "verification" : "completion",
                  state: status === "failed" ? "failed" : "done",
                  at: outcome.completedAt,
                  reason: outcome.reason,
                },
              ]),
        ],
      },
      turnRef: "round" + i,
      workspaceLabel,
      receivedAt,
      result: outcome,
      phases: status === "waitingAssistant" ? ["user"] : turn.phases,
    },
  };
});
let submitted = false;
let conflictFilter = false;
const meta = { asOf: now, currentDay, retentionHours: 24, enabled: true };
function page(items: unknown[]) {
  return { items, page: 1, pageSize: 12, totalCount: items.length };
}
// Never send a preview request to a running host.
httpClient.defaults.adapter = async (config) => {
  const { url } = config;
  const params = new URLSearchParams(location.search);
  if (params.has("slowAll")) {
    await new Promise((resolve) => setTimeout(resolve, 850));
  } else if (
    params.has("slow") &&
    (url === "/activity/capture-sessions" || url === "/agent-calls")
  )
    await new Promise((resolve) => setTimeout(resolve, 1200));
  const body = config.data ? JSON.parse(config.data) : {};
  const sample = examples.find(
    (e) =>
      e.summary.sessionRef === body.sessionRef ||
      e.round.turnRef === body.turnRef,
  );
  const failed = params.has("failed")
    ? examples.find((example) => example.round.result.status === "failed")
    : undefined;
  const linkedTurn = failed?.round ?? turn;
  const linkedSession = failed?.summary ?? session;
  const visibleCalls = failed
    ? [{ ...calls[0], startedAt: linkedTurn.receivedAt }, calls[1]]
    : calls;
  let data;
  if (url === "/settings/access-keys") data = { items: [], workspaces: [] };
  else if (url === "/agent-calls/availability")
    data = {
      currentDay,
      toolNames: ["session_capture"],
      collectionEnabled: true,
    };
  else if (url === "/agent-calls")
    data = {
      ...page(visibleCalls),
      asOf: now,
      coverage: {
        status: "complete",
        effectiveFrom: null,
        effectiveTo: null,
        reasons: [],
      },
    };
  else if (url === "/knowledge/workspaces")
    data = [{ id: key.id, name: "ContextDepot", path: "ContextDepot" }];
  else if (url === "/activity/capture-sessions") {
    conflictFilter =
      config.params.reason?.includes("skipped.conflict") ?? false;
    const metric = { turnCount: 1, itemCount: 1 };
    data = {
      ...meta,
      qualityVersion: 1,
      matchedTurnCount: conflictFilter ? 1 : 5,
      overview: {
        turnCount: 5,
        sessionCount: 5,
        created: metric,
        reused: metric,
        exclusions: metric,
        failures: { turnCount: 1, sessionCount: 1 },
        reasons: [
          { code: "skipped.conflict", turnCount: 1 },
          { code: "turn.retry_exhausted", turnCount: 1 },
        ],
      },
      data: page(
        conflictFilter
          ? [{ ...session, focusTurnRef: "turn", matchedTurnCount: 1 }]
          : [session, ...examples.map((e) => e.summary)],
      ),
    };
  } else if (url === "/contexts/reviews/from-capture") {
    submitted = true;
    data = {
      outcome: "created",
      review: { state: "linked", status: "open", reviewRef: "preview" },
    };
  } else if (url === "/activity/capture-sessions/turns")
    data = {
      ...meta,
      session:
        sample?.summary ??
        (conflictFilter
          ? { ...session, focusTurnRef: "turn", matchedTurnCount: 1 }
          : session),
      data: page([
        sample?.round ?? {
          ...turn,
          matched: conflictFilter,
          matchedCandidateIndices: conflictFilter ? [0] : [],
        },
      ]),
      focusIndex: JSON.parse(config.data).focusTurnRef ? 0 : null,
    };
  else if (url === "/activity/capture-sessions/turn/candidate")
    data = {
      asOf: now,
      until,
      review: submitted
        ? { state: "linked", status: "open", reviewRef: "preview" }
        : {
            state: "eligible",
            requestId: key.id,
            requestRef: "preview",
            candidateIndices: [0],
          },
      summary: "活动追踪默认显示最近 30 天的记录。",
      quote: "默认看最近 30 天。",
      targets: [
        {
          targetRef: "example",
          updated: false,
          summary: "活动追踪默认显示最近 7 天的记录。",
        },
      ],
    };
  else if (url === "/activity/capture-sessions/turn/related")
    data = {
      asOf: now,
      until,
      summary: "活动追踪默认显示最近 7 天的记录。",
      targets: [],
    };
  else if (url === "/activity/capture-sessions/turn")
    data = {
      asOf: now,
      state: "linked",
      turn: sample?.round ?? {
        ...turn,
        matched: conflictFilter,
        matchedCandidateIndices: conflictFilter ? [0] : [],
      },
      result: sample?.round.result ?? result,
    };
  else if (url?.startsWith("/agent-calls/")) {
    const call = visibleCalls.find((c) => url.includes(c.spanId));
    data = url.endsWith("/capture")
      ? {
          asOf: now,
          state: "final",
          result: call === visibleCalls[0] ? linkedTurn.result : result,
          ...(call === visibleCalls[0]
            ? {
                sessionRef: linkedSession.sessionRef,
                turnRef: linkedTurn.turnRef,
                turn: linkedTurn,
              }
            : {}),
        }
      : call;
  }
  if (!data) throw new Error("Unexpected preview request");
  return { data, config, headers: {}, status: 200, statusText: "OK" };
};
const language = new URLSearchParams(location.search).has("en") ? "en" : "zh";
document.documentElement.lang = language;
await initializeI18n(language);
createRoot(document.getElementById("preview")!).render(
  <MemoryRouter initialEntries={["/activity"]}>
    <ActivitySessionContext.Provider
      value={{ positions: new Map(), closeBackgrounds: new Map() }}
    >
      <Activity />
    </ActivitySessionContext.Provider>
  </MemoryRouter>,
);
