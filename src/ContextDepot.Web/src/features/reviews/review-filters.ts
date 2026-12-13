/** Only these parameters may cross the review list boundary. Paging belongs to the queue. */
export const extraFilters = {
  createdDays: {
    label: "created",
    options: {
      "1": "lastDay",
      "7": "lastWeek",
      "30": "lastMonth",
      "90": "lastQuarter",
    },
  },
  expiry: {
    label: "evidenceDeadline",
    options: { expiring: "dueSoon", expired: "pastDue", none: "noDeadline" },
  },
  targets: {
    label: "targetCount",
    options: {
      none: "noTargets",
      single: "oneTarget",
      multiple: "manyTargets",
    },
  },
} as const;
export type ExtraFilter = keyof typeof extraFilters;
export const extraKeys = Object.keys(extraFilters) as ExtraFilter[];
const keys = [
  "workspaceId",
  "contextId",
  "kind",
  "priority",
  "source",
  "q",
  "status",
  ...extraKeys,
];
/** Read the canonical filter set for search, status and pagination. */
export function reviewFilters(params: URLSearchParams) {
  const filters: Record<string, string> = {};
  for (const key of keys) {
    const value = params.get(key)?.trim();
    if (value) filters[key] = value;
  }
  return filters;
}
/** Preserve unrelated filters and drop incompatible deadlines when leaving history. */
export function reviewSearchPath(
  params: URLSearchParams,
  patch: Record<string, string>,
) {
  const next = new URLSearchParams(reviewFilters(params));
  for (const [key, raw] of Object.entries(patch)) {
    const value = raw.trim();
    if (
      !value ||
      (key !== "q" && value === "all") ||
      (key === "status" && value === "open")
    )
      next.delete(key);
    else next.set(key, value);
  }
  if (
    patch.status &&
    ["open", "snoozed"].includes(patch.status) &&
    next.get("expiry") === "expired"
  )
    next.delete("expiry");
  return next.size ? "/reviews?" + next : "/reviews";
}
