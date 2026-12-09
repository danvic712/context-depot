import { useContext, useEffect, useRef, useState } from "react";
import { Link, useLocation, useNavigate } from "react-router";
import { useTranslation } from "react-i18next";
import { PageHeader } from "@/components/content/PageHeader";
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import {
  ActivityAvailabilityStatusSkeleton,
  ActivityLedgerSkeleton,
} from "@/features/activity/activity-skeletons";
import { useRequestResource } from "@/hooks/use-request-resource";
import { getActivityAvailability } from "@/features/activity/activity-api";
import {
  activitySpanKey,
  type ActivitySpanIdentity,
} from "@/features/activity/activity-identity";
import { CallDetails } from "@/features/activity/CallDetails";
import { CallsActivity } from "@/features/activity/CallsActivity";
import { ActivitySessionContext } from "@/features/activity/activity-session";
import {
  activityLinkState,
  activityPath,
  activityViewKey,
  parseActivityState,
  recentActivityDates,
  type ActivityQuery,
} from "@/features/activity/activity-query";

type ActivityNavigationState = {
  activityQuery?: unknown;
  activityDetail?: { token: string; anchor: string };
};
const defaultQuery: ActivityQuery = { filters: {} };

/** Keep the shared timeline and its optional details in browser history, not in the URL. */
export default function Activity() {
  const { t } = useTranslation("activity", { keyPrefix: "page" });
  const session = useContext(ActivitySessionContext);
  const { state, key: locationKey } = useLocation() as {
    state: ActivityNavigationState | null;
    key: string;
  };
  const navigate = useNavigate();
  const [attempt, setAttempt] = useState(0);
  const [coverageTarget, setCoverageTarget] = useState<HTMLSpanElement | null>(
    null,
  );
  const availability = useRequestResource(
    "activity-availability",
    attempt,
    getActivityAvailability,
  );
  const metadata = availability.data;
  const query =
    state?.activityQuery === undefined
      ? defaultQuery
      : parseActivityState(state.activityQuery, metadata);
  const detail = state?.activityDetail;
  const background = query ? activityViewKey(query) : undefined;
  const callKey = query?.call ? activitySpanKey(query.call) : undefined;
  const previousDetail = useRef<
    { background: string; anchor?: string } | undefined
  >(undefined);

  useEffect(() => {
    let observedDay = new Date().toDateString();
    let timer: number | undefined;

    function checkDay() {
      window.clearTimeout(timer);
      const now = new Date();
      const day = now.toDateString();
      if (day !== observedDay) {
        observedDay = day;
        setAttempt((n) => n + 1);
      }
      const midnight = new Date(now);
      midnight.setHours(24, 0, 0, 0);
      timer = window.setTimeout(checkDay, midnight.getTime() - now.getTime());
    }

    function checkWhenVisible() {
      if (document.visibilityState === "visible") checkDay();
    }

    checkDay();
    document.addEventListener("visibilitychange", checkWhenVisible);
    window.addEventListener("focus", checkDay);
    window.addEventListener("pageshow", checkDay);
    return () => {
      window.clearTimeout(timer);
      document.removeEventListener("visibilitychange", checkWhenVisible);
      window.removeEventListener("focus", checkDay);
      window.removeEventListener("pageshow", checkDay);
    };
  }, []);

  useEffect(() => {
    if (!metadata || !query || query.dates) return;
    void navigate(activityPath, {
      replace: true,
      state: {
        ...state,
        ...activityLinkState({
          ...query,
          dates: recentActivityDates(metadata.currentDay),
        }),
      },
      preventScrollReset: true,
    });
  }, [metadata, query, state, navigate]);

  useEffect(() => {
    if (callKey && background) {
      previousDetail.current = { background, anchor: detail?.anchor };
      return;
    }
    const prior = previousDetail.current;
    previousDetail.current = undefined;
    if (!prior || prior.background !== background) return;
    const frame = requestAnimationFrame(() => {
      (
        document.getElementById(prior.anchor ?? "") ??
        document.getElementById("activity-calls-title")
      )?.focus({ preventScroll: true });
    });
    return () => cancelAnimationFrame(frame);
  }, [background, callKey, detail?.anchor]);

  function change(next: ActivityQuery) {
    const nextKey = activityViewKey(next);
    if (nextKey === background && !query?.call) return;
    session?.positions.delete(nextKey);
    void navigate(activityPath, {
      state: activityLinkState({ ...next, call: undefined }),
      preventScrollReset: true,
    });
  }

  function openCall(call: ActivitySpanIdentity, anchor: string) {
    if (!query || !background) return;
    const token = `${locationKey}:${anchor}`;
    session?.closeBackgrounds.set(token, background);
    void navigate(activityPath, {
      state: {
        activityDetail: { token, anchor },
        ...activityLinkState({ ...query, call }),
      },
      preventScrollReset: true,
    });
  }

  function closeCall() {
    if (!query?.call || !background) return;
    if (detail && session?.closeBackgrounds.get(detail.token) === background) {
      void navigate(-1);
      return;
    }
    void navigate(activityPath, {
      replace: true,
      state: activityLinkState({ ...query, call: undefined }),
      preventScrollReset: true,
    });
  }

  return (
    <section className="activity-page">
      <PageHeader
        title={t("title")}
        description={t("description")}
        actions={
          <p
            className="activity-collect"
            data-active={metadata?.collectionEnabled}
          >
            {metadata ? (
              <>
                <span className="activity-collect-dot" aria-hidden="true" />
                <span>
                  {t(metadata.collectionEnabled ? "enabled" : "disabled")}
                </span>
              </>
            ) : availability.pending && !availability.error ? (
              <ActivityAvailabilityStatusSkeleton />
            ) : null}
            <span ref={setCoverageTarget} className="activity-coverage-slot" />
            <Link to="/settings#activity-records">{t("settings")}</Link>
          </p>
        }
      />
      {!query ? (
        <RequestFeedback
          title={t("invalid")}
          description={t("invalidDescription")}
          recoveryAction={{
            label: t("reset"),
            onClick: () => {
              void navigate(activityPath, {
                replace: true,
                preventScrollReset: true,
              });
            },
          }}
        />
      ) : (
        <>
          {availability.error && (
            <RequestFeedback
              title={t("availabilityError")}
              failure={availability.error}
              pending={availability.pending}
              onRetry={() => setAttempt((n) => n + 1)}
            />
          )}
          {metadata && query.dates && background ? (
            <CallsActivity
              selectionKey={background}
              coverageTarget={coverageTarget}
              dates={query.dates}
              filters={query.filters}
              tools={metadata.toolNames}
              currentDay={metadata.currentDay}
              onSearch={(dates, filters) =>
                change({ ...query, dates, filters })
              }
              onOpenCall={openCall}
            />
          ) : (
            availability.pending && (
              <ActivityLedgerSkeleton label={t("loading")} />
            )
          )}
          {query.call && metadata && (
            <CallDetails
              key={callKey}
              identity={query.call}
              onClose={closeCall}
            />
          )}
        </>
      )}
    </section>
  );
}
