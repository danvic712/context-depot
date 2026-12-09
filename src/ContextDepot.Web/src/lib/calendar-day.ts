import { enUS, zhCN } from "react-day-picker/locale";

/** The shared calendar's locale for an interface language. */
export function calendarLocale(language: string) {
  return language.toLowerCase().startsWith("zh") ? zhCN : enUS;
}

/**
 * Parses a date-only value (YYYY-MM-DD) as a calendar day. The day is carried as UTC
 * midnight, so it does not shift by the viewer's offset. It is not an instant.
 */
export function calendarDay(value: string): Date {
  return new Date(`${value}T00:00:00Z`);
}

/** Formats a calendar day picked from the shared calendar back to YYYY-MM-DD. */
export function calendarDayValue(day: Date): string {
  return day.toISOString().slice(0, 10);
}

/** The viewer's local calendar day, carried as UTC midnight like every calendar day. */
export function localCalendarDay(now: Date = new Date()): Date {
  return new Date(Date.UTC(now.getFullYear(), now.getMonth(), now.getDate()));
}
