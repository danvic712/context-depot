/** Opaque W3C identity shared by a call and its knowledge events. */
export type ActivitySpanIdentity = { traceId: string; spanId: string };

/** Accepts only canonical lowercase, nonzero W3C IDs, without interpreting them. */
export function parseActivitySpanIdentity(
  value: unknown,
): ActivitySpanIdentity | null {
  if (typeof value !== "object" || value === null || Array.isArray(value))
    return null;
  const { traceId, spanId } = value as Record<string, unknown>;
  if (
    typeof traceId !== "string" ||
    traceId.length !== 32 ||
    typeof spanId !== "string" ||
    spanId.length !== 16 ||
    /[^0-9a-f]/.test(traceId) ||
    /[^0-9a-f]/.test(spanId) ||
    !/[1-9a-f]/.test(traceId) ||
    !/[1-9a-f]/.test(spanId)
  )
    return null;
  return { traceId, spanId };
}

/** Stable call key for rows, focus restoration and detail request state. */
export function activitySpanKey({ traceId, spanId }: ActivitySpanIdentity) {
  return `activity-span-${traceId}-${spanId}`;
}

/** A Span event position is only unique within its trace/span pair. */
export function activityEventKey(
  event: ActivitySpanIdentity & { eventIndex: number },
) {
  return `${activitySpanKey(event)}-event-${event.eventIndex}`;
}
