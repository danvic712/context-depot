/** The browser's IANA time zone, independent of the interface language. */
export function activityTimeZone(): string {
  return new Intl.DateTimeFormat().resolvedOptions().timeZone || "UTC";
}

/** Get the local calendar date of an instant without changing its sort order. */
export function activityLocalDay(value: string): string {
  const date = new Date(value);
  const year = String(date.getFullYear()).padStart(4, "0");
  const month = String(date.getMonth() + 1).padStart(2, "0");
  const day = String(date.getDate()).padStart(2, "0");
  return `${year}-${month}-${day}`;
}

/** Render an instant in the browser's local time zone. */
export function activityTime(value: string, locale: string): string {
  return new Intl.DateTimeFormat(locale, {
    dateStyle: "medium",
    timeStyle: "medium",
  }).format(new Date(value));
}

/** A compact calendar date with a secondary weekday and full date. */
export interface ActivityDayLabel {
  month: string;
  day: string;
  weekday: string;
  /** Accessible/hover label carrying the full date, including the year. */
  full: string;
}

/** Format a date-only group without applying an offset to its calendar day. */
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

/** Local clock-only label for a timestamp, once the header carries its date. */
export function activityClock(value: string, locale: string): string {
  return new Intl.DateTimeFormat(locale, {
    timeStyle: "short",
  }).format(new Date(value));
}
