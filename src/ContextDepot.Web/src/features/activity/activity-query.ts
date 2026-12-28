import {
  parseActivitySpanIdentity,
  type ActivitySpanIdentity,
} from "./activity-identity";

export const outcomes = ["succeeded", "failed", "canceled"] as const;
export type ActivityOutcome = (typeof outcomes)[number];
export type ActivityDates = { fromDay: string; toDay: string };
export interface CallFilters {
  accessKeyId?: string;
  agentSource?: string;
  toolName?: string;
  outcome?: ActivityOutcome;
}
export type ActivityQuery = {
  dates?: ActivityDates;
  call?: ActivitySpanIdentity;
  filters: CallFilters;
};

const dayMs = 86_400_000;
const uuid = /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i;

/** Normalize the declared ASCII tag using the service's whitespace and casing rules. */
export function normalizeAgentSource(value: string): string | undefined {
  const trimmed = value.replace(/^[ \t]+|[ \t]+$/g, "");
  return /^[a-zA-Z0-9][a-zA-Z0-9._-]{0,63}$/.test(trimmed)
    ? trimmed.toLowerCase()
    : undefined;
}

/** Check calendar validity, not just the query parameter's shape. */
export function isCalendarDay(value: string): boolean {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value) || value.startsWith("0000"))
    return false;
  const time = Date.parse(value);
  return (
    Number.isFinite(time) && new Date(time).toISOString().slice(0, 10) === value
  );
}

/** Shift an already-validated calendar day without using the browser's time zone. */
export function shiftCalendarDay(day: string, delta: number): string {
  return new Date(Date.parse(day) + delta * dayMs).toISOString().split("T")[0];
}

/** Inclusive UI window ending on the supplied local calendar day; the wire end is exclusive. */
export function recentActivityDates(today: string, length = 7): ActivityDates {
  return {
    fromDay: shiftCalendarDay(today, 1 - length),
    toDay: shiftCalendarDay(today, 1),
  };
}

/** Edit just one inclusive calendar field while keeping the API end exclusive. */
export function editActivityDate(
  dates: ActivityDates,
  field: keyof ActivityDates,
  day: string,
): ActivityDates {
  return field === "fromDay"
    ? { ...dates, fromDay: day }
    : { ...dates, toDay: shiftCalendarDay(day, 1) };
}

/** Validate the API window without rejecting old but otherwise valid history. */
export function validActivityDates(
  dates: ActivityDates,
  today?: string,
): boolean {
  const { fromDay, toDay } = dates;
  const length = (Date.parse(toDay) - Date.parse(fromDay)) / dayMs;
  return (
    isCalendarDay(fromDay) &&
    isCalendarDay(toDay) &&
    length > 0 &&
    length <= 90 &&
    (!today || toDay <= shiftCalendarDay(today, 1))
  );
}

/** The activity route never carries query parameters; view state travels in history state. */
export const activityPath = "/activity";

/** Link state for an in-app navigation into a specific activity view. */
export function activityLinkState(query: ActivityQuery): {
  activityQuery: ActivityQuery;
} {
  return { activityQuery: query };
}

/** Stable key for the non-detail view behind a state, driving pager and session maps. */
export function activityViewKey(query: ActivityQuery): string {
  const { dates, filters } = query;
  return JSON.stringify([
    dates?.fromDay,
    dates?.toDay,
    filters.accessKeyId,
    filters.agentSource,
    filters.toolName,
    filters.outcome,
  ]);
}

/** Validate a stored view state; return null for anything malformed. */
export function parseActivityState(
  value: unknown,
  available?: { currentDay: string; toolNames: string[] },
): ActivityQuery | null {
  if (typeof value !== "object" || value === null || Array.isArray(value))
    return null;
  const record = value as Record<string, unknown>;
  const params = new URLSearchParams();
  const set = (key: string, entry: unknown) => {
    // Only strings travel in history state; anything else is a malformed entry.
    if (typeof entry === "string") params.set(key, entry);
  };
  set("tab", record.tab);
  if (record.callId !== undefined) return null;
  const call =
    record.call === undefined
      ? undefined
      : parseActivitySpanIdentity(record.call);
  if (call === null) return null;
  if (record.dates && typeof record.dates === "object") {
    const dates = record.dates as Record<string, unknown>;
    set("fromDay", dates.fromDay);
    set("toDay", dates.toDay);
  }
  // Older entries can include a knowledge tab, selection and version. Read only
  // the shared timeline state, regardless of whether that retired scope was valid.
  if (record.filters && typeof record.filters === "object") {
    const filters = record.filters as Record<string, unknown>;
    for (const key of [
      "accessKeyId",
      "agentSource",
      "toolName",
      "outcome",
    ] as const)
      set(key, filters[key]);
  }
  return parseActivityQuery(params, available, call);
}

/** Validate the timeline filters and date window alongside its parsed detail identity. */
function parseActivityQuery(
  params: URLSearchParams,
  available?: { currentDay: string; toolNames: string[] },
  call?: ActivitySpanIdentity,
): ActivityQuery | null {
  const tab = params.get("tab") ?? "calls";
  if (tab !== "calls" && tab !== "knowledge") return null;
  const fromDay = params.get("fromDay");
  const toDay = params.get("toDay");
  let dates: ActivityDates | undefined;
  if (fromDay !== null || toDay !== null) {
    if (
      !fromDay ||
      !toDay ||
      !validActivityDates({ fromDay, toDay }, available?.currentDay)
    )
      return null;
    dates = { fromDay, toDay };
  }
  const accessKeyId = params.get("accessKeyId") ?? undefined;
  const sourceParam = params.get("agentSource");
  const agentSource =
    sourceParam === null ? undefined : normalizeAgentSource(sourceParam);
  const toolName = params.get("toolName") ?? undefined;
  const outcome = params.get("outcome") ?? undefined;
  if (
    (accessKeyId !== undefined && !uuid.test(accessKeyId)) ||
    (sourceParam !== null && !agentSource) ||
    (toolName !== undefined &&
      (!/^[a-zA-Z0-9_.-]+$/.test(toolName) ||
        (available && !available.toolNames.includes(toolName)))) ||
    (outcome !== undefined &&
      outcome !== "succeeded" &&
      outcome !== "failed" &&
      outcome !== "canceled")
  )
    return null;
  const filters: CallFilters = { accessKeyId, agentSource, toolName, outcome };
  return { dates, call, filters };
}
