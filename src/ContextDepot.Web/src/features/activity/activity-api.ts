import {
  parseActivitySpanIdentity,
  type ActivitySpanIdentity,
} from "./activity-identity";
import { httpRequest } from "@/lib/http-client";
import {
  responseCount,
  responseDate,
  responseRecord,
  responseText,
} from "@/lib/response-values";
import {
  isCalendarDay,
  outcomes,
  normalizeAgentSource,
  type ActivityDates,
  type CallFilters,
} from "./activity-query";
import { activityTimeZone } from "./activity-time";

function array<T>(value: unknown, parse: (entry: unknown) => T): T[] {
  if (!Array.isArray(value)) throw new Error("Invalid activity collection");
  return value.map(parse);
}
function nullable<T>(value: unknown, parse: (entry: unknown) => T): T | null {
  return value === null ? null : parse(value);
}
function member<T extends string>(value: unknown, choices: readonly T[]): T {
  const match = choices.find((entry) => entry === value);
  if (!match) throw new Error("Invalid activity discriminator");
  return match;
}
function id(value: unknown) {
  const text = responseText(value);
  if (!/^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(text))
    throw new Error("Invalid activity ID");
  return text;
}

const presentations = [
  "contextResult",
  "contextDetail",
  "excerpt",
  "fullDocument",
] as const;
const coverageStatuses = [
  "complete",
  "partial",
  "unknown",
  "disabled",
] as const;
const coverageReasons = [
  "collectionDisabled",
  "beforeCollection",
  "knownGap",
  "coverageUnknown",
] as const;

function parseAvailability(value: unknown) {
  const { collectionEnabled, currentDay, toolNames } = responseRecord(value);
  if (
    typeof collectionEnabled !== "boolean" ||
    typeof currentDay !== "string" ||
    !isCalendarDay(currentDay)
  )
    throw new Error("Invalid activity availability");
  return {
    collectionEnabled,
    currentDay,
    toolNames: array(toolNames, responseText),
  };
}

function parseDated(page: Record<string, unknown>) {
  const coverage = responseRecord(page.coverage);
  return {
    asOf: responseDate(page.asOf),
    coverage: {
      status: member(coverage.status, coverageStatuses),
      effectiveFrom: nullable(coverage.effectiveFrom, responseDate),
      effectiveTo: nullable(coverage.effectiveTo, responseDate),
      reasons: array(coverage.reasons, (reason) =>
        member(reason, coverageReasons),
      ),
    },
  };
}
export type ActivityCoverage = ReturnType<typeof parseDated>["coverage"];

/** Validate native identities before they can reach history, row keys or URL paths. */
function spanIdentity(value: unknown) {
  const identity = parseActivitySpanIdentity(value);
  if (!identity) throw new Error("Invalid activity span identity");
  return identity;
}

function parseCall(value: unknown) {
  const row = responseRecord(value);
  const key = responseRecord(row.accessKey);
  return {
    ...spanIdentity(row),
    startedAt: responseDate(row.startedAt),
    durationMs: responseCount(row.durationMs),
    toolName: responseText(row.toolName),
    outcome: member(row.outcome, outcomes),
    agentSource: nullable(row.agentSource, (value) => {
      const source = responseText(value);
      if (source === "unknown" || normalizeAgentSource(source) !== source)
        throw new Error("Invalid activity source");
      return source;
    }),
    accessKey: { id: id(key.id), label: nullable(key.label, responseText) },
  };
}
function parseDetail(value: unknown) {
  return {
    ...parseCall(value),
    errorCategory: nullable(responseRecord(value).errorCategory, responseText),
  };
}

function parseKnowledge(value: unknown) {
  const row = responseRecord(value);
  const workspace = responseRecord(row.workspace);
  return {
    type: member(row.type, ["context", "document"] as const),
    id: id(row.id),
    title: nullable(row.title, responseText),
    workspace: {
      id: id(workspace.id),
      path: nullable(workspace.path, responseText),
      label: nullable(workspace.label, responseText),
    },
  };
}
function parseVersion(value: unknown) {
  const { kind, contentHash } = responseRecord(value);
  if (kind === "unknown" && contentHash === null)
    return { kind, contentHash } as const;
  if (
    kind === "known" &&
    typeof contentHash === "string" &&
    /^[0-9a-f]{64}$/.test(contentHash)
  )
    return { kind, contentHash } as const;
  throw new Error("Invalid activity version");
}
/** An event uses the same native span identity plus a zero-based backend int32 index. */
function parseDelivery(value: unknown) {
  const row = responseRecord(value);
  const eventIndex = responseCount(row.eventIndex);
  if (eventIndex > 2_147_483_647)
    throw new Error("Invalid activity event position");
  return {
    ...spanIdentity(row),
    eventIndex,
    servedAt: responseDate(row.servedAt),
    toolName: responseText(row.toolName),
    presentation: member(row.presentation, presentations),
    knowledge: parseKnowledge(row.knowledge),
    versions: array(row.versions, parseVersion),
  };
}
export type AgentCallSummary = ReturnType<typeof parseCall>;
export type AgentCallDetail = ReturnType<typeof parseDetail>;
export type ActivityPage<T> = {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
};

export function parsePage<T>(
  page: Record<string, unknown>,
  parseItem: (entry: unknown) => T,
): ActivityPage<T> {
  return {
    items: array(page.items, parseItem),
    totalCount: responseCount(page.totalCount),
    page: responseCount(page.page, 1),
    pageSize: responseCount(page.pageSize, 1),
  };
}
/** Read collection configuration and the server's current day in the browser's zone. */
export function getActivityAvailability(signal: AbortSignal) {
  return httpRequest({
    url: "/agent-calls/availability",
    params: { timeZone: activityTimeZone() },
    signal,
    parse: parseAvailability,
  });
}
/** Read an independently paginated, dated call query. */
export function getAgentCalls(
  dates: ActivityDates,
  filters: CallFilters,
  page: number,
  pageSize: number,
  signal: AbortSignal,
) {
  return httpRequest({
    url: "/agent-calls",
    params: {
      ...dates,
      ...filters,
      timeZone: activityTimeZone(),
      page,
      pageSize,
    },
    signal,
    parse: (value) => {
      const row = responseRecord(value);
      return { ...parsePage(row, parseCall), ...parseDated(row) };
    },
  });
}
function callUrl(call: ActivitySpanIdentity) {
  const { traceId, spanId } = spanIdentity(call);
  return `/agent-calls/${traceId}/${spanId}`;
}

/** Read the whole call, without using background list filters. */
export function getCallDetail(call: ActivitySpanIdentity, signal: AbortSignal) {
  return httpRequest({
    url: callUrl(call),
    signal,
    parse: parseDetail,
  });
}
/** Read deliveries from a successful call, independently of the background date range. */
export function getCallDeliveries(
  call: ActivitySpanIdentity,
  page: number,
  pageSize: number,
  signal: AbortSignal,
) {
  return httpRequest({
    url: `${callUrl(call)}/deliveries`,
    params: { page, pageSize },
    signal,
    parse: (value) => parsePage(responseRecord(value), parseDelivery),
  });
}
