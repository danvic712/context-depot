import { Settings2 } from "lucide-react";
import { useContext, useEffect, useRef, useState } from "react";
import { Link, useLocation, useNavigate } from "react-router";
import { useTranslation } from "react-i18next";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { CaptureSessions } from "@/features/activity/CaptureSessions";
import type { SessionQuery } from "@/features/activity/capture-api";
import { PageHeader } from "@/components/content/PageHeader";
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import {
  ActivityAvailabilityStatusSkeleton,
  ActivityLedgerSkeleton,
  ActivityRefreshSkeleton,
} from "@/features/activity/activity-skeletons";
import { useNavigationIndicatorMotion } from "@/hooks/use-navigation-indicator-motion";
import { useCalendarDayChange } from "@/hooks/use-calendar-day-change";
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
  captures?: boolean;
  captureQuery?: SessionQuery;
  captureDrill?: boolean;
  activityQuery?: unknown;
  activityDetail?: { token: string; anchor: string; toolName?: string };
};
const defaultCapture: SessionQuery = { page: 1, pageSize: 12 };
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
  const { t: caption } = useTranslation("activity", { keyPrefix: "capture" });
  const captures = state?.captures === true;
  const tab = captures ? "captures" : "calls";
  const tabList = useRef<HTMLDivElement>(null);
  useNavigationIndicatorMotion(tabList, tab);
  const captureQuery = state?.captureQuery ?? defaultCapture;
  const [attempt, setAttempt] = useState(0);
  const [coverageTarget, setCoverageTarget] = useState<HTMLSpanElement | null>(
    null,
  );
  const [refreshTarget, setRefreshTarget] = useState<HTMLSpanElement | null>(
    null,
  );
  const [captureStatus, setCaptureStatus] = useState<HTMLSpanElement | null>(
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

  useCalendarDayChange(() => setAttempt((n) => n + 1));

  useEffect(() => {
    if (captures || !metadata || !query || query.dates) return;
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
  }, [captures, metadata, query, state, navigate]);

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
      state: {
        captureQuery,
        ...activityLinkState({ ...next, call: undefined }),
      },
      preventScrollReset: true,
    });
  }

  function openCall(
    call: ActivitySpanIdentity,
    anchor: string,
    toolName: string,
  ) {
    if (!query || !background) return;
    const token = `${locationKey}:${anchor}`;
    session?.closeBackgrounds.set(token, background);
    void navigate(activityPath, {
      state: {
        captureQuery,
        activityDetail: { token, anchor, toolName },
        ...activityLinkState({ ...query, call }),
      },
      preventScrollReset: true,
    });
  }

  function closeCall() {
    if (!query?.call || !background) return;
    if (detail && session?.closeBackgrounds.get(detail.token) === background) {
      // The session drill adds a history entry inside the same drawer.
      void navigate(state?.captureDrill ? -2 : -1);
      return;
    }
    void navigate(activityPath, {
      replace: true,
      state: {
        captureQuery,
        ...activityLinkState({ ...query, call: undefined }),
      },
      preventScrollReset: true,
    });
  }

  return (
    <section className="activity-page">
      <PageHeader
        title={t("title")}
        description={t("description")}
        actions={
          captures ? (
            <span className="activity-capture-status" ref={setCaptureStatus} />
          ) : (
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
              <span
                ref={setCoverageTarget}
                className="activity-coverage-slot"
              />
              <Link to="/settings#activity-records">
                <Settings2 aria-hidden="true" className="size-3.5" />
                {t("settings")}
              </Link>
            </p>
          )
        }
      />
      <Tabs
        className="activity-tabs grid min-w-0 gap-4"
        value={tab}
        onValueChange={(value) =>
          void navigate(activityPath, {
            state: { ...state, captures: value === "captures", captureQuery },
            preventScrollReset: true,
          })
        }
      >
        <header className="activity-tab-bar">
          <TabsList ref={tabList}>
            <TabsTrigger data-navigation-item="calls" value="calls">
              {caption("calls")}
            </TabsTrigger>
            <TabsTrigger data-navigation-item="captures" value="captures">
              {caption("sessions")}
            </TabsTrigger>
          </TabsList>
          <span ref={setRefreshTarget} className="activity-refresh">
            {!captures && !metadata && availability.pending && (
              <ActivityRefreshSkeleton />
            )}
          </span>
        </header>
        {captures ? (
          <TabsContent key="captures" value="captures">
            <CaptureSessions
              key={JSON.stringify(captureQuery)}
              currentDay={metadata?.currentDay}
              statusTarget={captureStatus}
              refreshTarget={refreshTarget}
              query={captureQuery}
              submit={(next) =>
                void navigate(activityPath, {
                  state: { ...state, captures: true, captureQuery: next },
                  preventScrollReset: true,
                })
              }
            />
          </TabsContent>
        ) : (
          <TabsContent value="calls">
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
                    refreshTarget={refreshTarget}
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
                    toolName={detail?.toolName}
                    onClose={closeCall}
                  />
                )}
              </>
            )}
          </TabsContent>
        )}
      </Tabs>
    </section>
  );
}
