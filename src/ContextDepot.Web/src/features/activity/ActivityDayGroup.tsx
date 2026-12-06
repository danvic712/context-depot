import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { activityDayLabel } from "./activity-time";

/** Group the page's records under a compact local calendar date. */
export function ActivityDayGroup({
  day,
  children,
}: {
  day: string;
  children: ReactNode;
}) {
  const { i18n } = useTranslation();
  const locale = i18n.resolvedLanguage ?? i18n.language;
  const label = activityDayLabel(day, locale);
  return (
    <li className="activity-day">
      <header className="activity-day-stamp">
        <span className="activity-day-tile">
          <time dateTime={day} title={label.full}>
            <span className="activity-day-month" aria-hidden="true">
              {label.month}
            </span>
            <span className="activity-day-number" aria-hidden="true">
              {label.day}
            </span>
            <span className="sr-only">{label.full}</span>
          </time>
          <span className="activity-day-weekday">{label.weekday}</span>
        </span>
      </header>
      <ol role="list" className="activity-day-items">
        {children}
      </ol>
    </li>
  );
}
