/** Render timestamps in UTC, even when the browser runs in another time zone. */
export function activityTime(value: string, locale: string): string {
  return new Intl.DateTimeFormat(locale, {
    timeZone: "UTC",
    dateStyle: "medium",
    timeStyle: "medium",
  }).format(new Date(value));
}

/** A compact UTC calendar date with a secondary weekday and full date. */
export interface ActivityDayLabel {
  month: string;
  day: string;
  weekday: string;
  /** Accessible/hover label carrying the full date, including the year. */
  full: string;
}

/** Localize the date label and its secondary weekday without changing the UTC group. */
export function activityDayLabel(
  value: string,
  locale: string,
): ActivityDayLabel {
  const date = new Date(`${value}T00:00:00Z`);
  const formatter = (options: Intl.DateTimeFormatOptions) =>
    new Intl.DateTimeFormat(locale, { timeZone: "UTC", ...options });
  return {
    month: formatter({ month: "short" }).format(date),
    day:
      formatter({ day: "2-digit" })
        .formatToParts(date)
        .find(({ type }) => type === "day")?.value ?? value.slice(-2),
    weekday: formatter({ weekday: "short" }).format(date),
    full: formatter({ dateStyle: "medium" }).format(date),
  };
}

/** Compact UTC stamp for coverage evidence: 2026-11-29 10:00. */
export function activityStamp(value: string): string {
  return new Date(value).toISOString().slice(0, 16).replace("T", " ");
}

/** Clock-only label for a timestamp, once the day header carries the date. */
export function activityClock(value: string, locale: string): string {
  return new Intl.DateTimeFormat(locale, {
    timeZone: "UTC",
    timeStyle: "short",
  }).format(new Date(value));
}
