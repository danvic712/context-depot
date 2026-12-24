import { createRoot } from "react-dom/client";
import { MemoryRouter } from "react-router";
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
const turn = {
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
};
const meta = { asOf: now, currentDay, retentionHours: 24, enabled: true };
function page(items: unknown[]) {
  return { items, page: 1, pageSize: 12, totalCount: items.length };
}
// Never send a preview request to a running host.
httpClient.defaults.adapter = async (config) => {
  const { url } = config;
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
      ...page(calls),
      asOf: now,
      coverage: {
        status: "complete",
        effectiveFrom: null,
        effectiveTo: null,
        reasons: [],
      },
    };
  else if (url === "/activity/capture-sessions")
    data = { ...meta, data: page([session]) };
  else if (url === "/activity/capture-sessions/turns")
    data = {
      ...meta,
      session,
      data: page([turn]),
      focusIndex: JSON.parse(config.data).focusTurnRef ? 0 : null,
    };
  else if (url === "/activity/capture-sessions/turn")
    data = { state: "linked", turn, result };
  else if (url?.startsWith("/agent-calls/")) {
    const call = calls.find((c) => url.includes(c.spanId));
    data = url.endsWith("/capture")
      ? {
          state: "final",
          result,
          ...(call === calls[0]
            ? { sessionRef: "session", turnRef: "turn", turn }
            : {}),
        }
      : call;
  }
  if (!data) throw new Error("Unexpected preview request");
  return { data, config, headers: {}, status: 200, statusText: "OK" };
};
await initializeI18n("zh");
createRoot(document.getElementById("preview")!).render(
  <MemoryRouter initialEntries={["/activity"]}>
    <Activity />
  </MemoryRouter>,
);
