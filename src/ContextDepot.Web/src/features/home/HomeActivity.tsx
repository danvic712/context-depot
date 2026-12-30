import { useState } from "react";
import { HistoryIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button } from "@/components/ui/button";
import { CallOutcomeBadge } from "@/features/activity/CallOutcomeBadge";
import {
  getActivityAvailability,
  getAgentCalls,
} from "@/features/activity/activity-api";
import { activitySpanKey } from "@/features/activity/activity-identity";
import {
  activityPath,
  recentActivityDates,
} from "@/features/activity/activity-query";
import { activityTime } from "@/features/activity/activity-time";
import { activityToolCopy } from "@/features/activity/activity-tool-copy";
import { useCalendarDayChange } from "@/hooks/use-calendar-day-change";
import { useRequestResource } from "@/hooks/use-request-resource";

async function loadRecentActivity(signal: AbortSignal) {
  const { currentDay, collectionEnabled } =
    await getActivityAvailability(signal);
  const { items } = await getAgentCalls(
    recentActivityDates(currentDay),
    {},
    1,
    5,
    signal,
  );
  return { items, collectionEnabled };
}

export function HomeActivity() {
  const { t, i18n } = useTranslation();
  const { t: activityText } = useTranslation("activity");
  const locale = i18n.resolvedLanguage ?? i18n.language;
  const [attempt, setAttempt] = useState(0);
  const refresh = () => setAttempt((value) => value + 1);
  useCalendarDayChange(refresh);
  const { data, error, pending } = useRequestResource(
    "home-activity",
    attempt,
    loadRecentActivity,
  );

  return (
    <section className="home-activity" aria-labelledby="home-activity-title">
      <header className="home-activity-header">
        <h2 id="home-activity-title">
          <HistoryIcon aria-hidden="true" />
          {t("homeActivityTitle")}
        </h2>
        <span>{t("homeActivityWindow")}</span>
      </header>
      <div className="home-activity-body" aria-busy={pending}>
        {error ? (
          <div className="home-activity-error">
            <p role="status">{t("homeActivityError")}</p>
            {error.retryable && (
              <Button variant="link" onClick={refresh} disabled={pending}>
                {t("retry")}
              </Button>
            )}
          </div>
        ) : data ? (
          <>
            {!data.collectionEnabled && <p>{t("homeActivityDisabled")}</p>}
            {data.items.length > 0 ? (
              <ul>
                {data.items.map((call) => (
                  <li key={activitySpanKey(call)} data-outcome={call.outcome}>
                    <div>
                      <strong>
                        {activityToolCopy(activityText, call.toolName).title ??
                          activityText("calls.unknownOperation")}
                      </strong>
                      <time dateTime={call.startedAt}>
                        {activityTime(call.startedAt, locale)}
                      </time>
                    </div>
                    <CallOutcomeBadge outcome={call.outcome} />
                  </li>
                ))}
              </ul>
            ) : (
              data.collectionEnabled && <p>{t("homeActivityEmpty")}</p>
            )}
          </>
        ) : (
          <p role="status">{t("loading")}</p>
        )}
      </div>
      <footer className="home-activity-footer">
        <Button variant="link" asChild>
          <Link to={activityPath}>{t("homeActivityView")}</Link>
        </Button>
        <Button variant="link" asChild>
          <Link to={activityPath} state={{ captures: true }}>
            {activityText("capture.sessions")}
          </Link>
        </Button>
      </footer>
    </section>
  );
}
