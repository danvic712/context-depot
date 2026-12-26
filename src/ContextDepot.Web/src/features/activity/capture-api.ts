import { httpRequest } from "@/lib/http-client";
import {
  responseRecord,
  responseText,
  responseDate,
  responseCount,
} from "@/lib/response-values";
import { parsePage } from "./activity-api";
import { activityTimeZone } from "./activity-time";
import type { ActivityDates } from "./activity-query";
import type { ActivitySpanIdentity } from "./activity-identity";

export const resultFilters = [
  "noCreated",
  "hasCreated",
  "hasExclusions",
  "unmatched",
  "waiting",
  "failed",
  "unknown",
] as const;
export type SessionQuery = {
  dates?: ActivityDates;
  source?: string;
  result?: string;
  accessKeyId?: string;
  page: number;
  pageSize: number;
};
const root = "/activity/capture-sessions";
const headers = { "X-ContextDepot-Management": "web" };

function flag(value: unknown) {
  if (typeof value !== "boolean") throw new Error("Invalid capture flag");
  return value;
}
function text(value: unknown) {
  return value == null ? undefined : responseText(value);
}
function list(value: unknown): unknown[] {
  if (!Array.isArray(value)) throw new Error("Invalid capture list");
  return value;
}
/** Require contiguous candidate indices and recover a shared reason for earlier snapshots. */
function conclusion(value: unknown) {
  const r = responseRecord(value);
  const candidates = list(r.candidates ?? []).map((item, i) => {
    const c = responseRecord(item);
    if (responseCount(c.index) !== i || i > 2)
      throw new Error("Invalid candidate index");
    return {
      index: i,
      outcome: responseText(c.outcome),
      reason: text(c.reason),
    };
  });
  return {
    status: responseText(r.status),
    reason:
      text(r.reason) ??
      (candidates.every((c) => c.reason === candidates[0]?.reason)
        ? candidates[0]?.reason
        : undefined),
    completedAt: r.completedAt ? responseDate(r.completedAt) : undefined,
    createdCount:
      r.createdCount == null ? undefined : responseCount(r.createdCount),
    reusedCount:
      r.reusedCount == null ? undefined : responseCount(r.reusedCount),
    candidates,
  };
}
/** Parse a visible turn with its opaque reference, observed phases and recorded outcome. */
function parseTurn(value: unknown) {
  const r = responseRecord(value);
  return {
    turnRef: responseText(r.turnRef),
    receivedAt: responseDate(r.receivedAt),
    workspaceLabel: text(r.workspaceLabel),
    matched: flag(r.matched),
    phases: list(r.phases).map(responseText),
    routingState: text(r.routingState),
    processingStage: text(r.processingStage),
    nextAttemptAt: r.nextAttemptAt ? responseDate(r.nextAttemptAt) : undefined,
    result: conclusion(r.result),
  };
}
/** Require one status per visible turn and only expose a summary reason for a single turn. */
function parseSession(value: unknown) {
  const r = responseRecord(value);
  const counts = Object.entries(responseRecord(r.statusCounts)).map(
    ([k, v]) => [k, responseCount(v)] as const,
  );
  const total = responseCount(r.turnCount, 1);
  if (counts.reduce((n, [, v]) => n + v, 0) !== total)
    throw new Error("Invalid turn counts");
  return {
    sessionRef: responseText(r.sessionRef),
    source: responseText(r.source),
    lastTurnAt: responseDate(r.lastTurnAt),
    workspaceLabel: text(r.workspaceLabel),
    workspaceCount: responseCount(r.workspaceCount),
    hasUnbound: flag(r.hasUnbound),
    turnCount: total,
    reason: total === 1 ? text(r.reason) : undefined,
    createdCount: responseCount(r.createdCount),
    reusedCount: responseCount(r.reusedCount),
    exclusionCount: responseCount(r.exclusionCount),
    counts,
  };
}
/** Drop expired navigation and never infer a conclusion from the call outcome. */
export function parseCaptureDetail(value: unknown) {
  const r = responseRecord(value);
  const state = responseText(r.state);
  if (
    !["final", "linked", "unavailable", "disabled", "finalizing"].includes(
      state,
    )
  )
    throw new Error("Invalid capture state");
  const visible = state === "final" || state === "linked";
  return {
    state,
    result: visible ? conclusion(r.result) : undefined,
    turn: visible && r.turn ? parseTurn(r.turn) : undefined,
    sessionRef: visible ? text(r.sessionRef) : undefined,
    turnRef: visible ? text(r.turnRef) : undefined,
  };
}
/** Validate the snapshot independently of call collection availability. */
export function parseCapturePage<T>(
  value: unknown,
  parse: (item: unknown) => T,
) {
  const r = responseRecord(value);
  const enabled = flag(r.enabled);
  return {
    enabled,
    asOf: responseDate(r.asOf),
    currentDay: responseText(r.currentDay),
    retentionHours: responseCount(r.retentionHours),
    data: enabled ? parsePage(responseRecord(r.data), parse) : undefined,
    session: enabled && r.session ? parseSession(r.session) : undefined,
    focusIndex: r.focusIndex == null ? undefined : responseCount(r.focusIndex),
  };
}
export type SessionRow = ReturnType<typeof parseSession>;
export type Round = ReturnType<typeof parseTurn>;
/** Query by call identity or send a transient turn locator only in the request body. */
export function captureDetail(
  target: ActivitySpanIdentity | string,
  signal: AbortSignal,
) {
  return httpRequest({
    ...(typeof target === "string"
      ? {
          url: root + "/turn",
          method: "POST",
          headers,
          data: { turnRef: target },
        }
      : { url: `/agent-calls/${target.traceId}/${target.spanId}/capture` }),
    signal,
    parse: parseCaptureDetail,
  });
}
/** Submit local calendar bounds and session-level filters. */
export function captureSessions(
  { dates, ...query }: SessionQuery,
  signal: AbortSignal,
) {
  return httpRequest({
    url: root,
    params: { ...dates, ...query, timeZone: activityTimeZone() },
    signal,
    parse: (v) => parseCapturePage(v, parseSession),
  });
}
/** Resolve a page or the page containing an explicitly linked turn. */
export function captureTurns(
  sessionRef: string,
  focusTurnRef: string | undefined,
  page: number,
  pageSize: number,
  signal: AbortSignal,
) {
  return httpRequest({
    url: root + "/turns",
    method: "POST",
    headers,
    data: { sessionRef, focusTurnRef, page, pageSize },
    signal,
    parse: (v) => parseCapturePage(v, parseTurn),
  });
}
