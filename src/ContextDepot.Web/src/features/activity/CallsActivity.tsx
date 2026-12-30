import { createPortal } from "react-dom";
import { useCallback, useContext, useState } from "react";
import { useTranslation } from "react-i18next";
import { HistoryIcon, SlidersHorizontalIcon } from "lucide-react";
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { ActivityCallRow } from "./ActivityCallRow";
import { ActivityCoverageNotice } from "./ActivityCoverageNotice";
import { ActivityFilters } from "./ActivityFilters";
import { ActivityDayGroup } from "./ActivityDayGroup";
import { ActivityRefresh } from "./ActivityRefresh";
import { ActivityEmpty } from "./ActivityEmpty";
import {
  activitySpanKey,
  type ActivitySpanIdentity,
} from "./activity-identity";
import { ActivityResultsSkeleton } from "./activity-skeletons";
import { getAgentCalls, type AgentCallSummary } from "./activity-api";
import {
  activityViewKey,
  type ActivityDates,
  type CallFilters,
} from "./activity-query";
import { ActivityListPagination } from "./ActivityListPagination";
import { ActivityRecordPagination } from "./ActivityPaginationLayout";
import { useActivityPager } from "./use-activity-pager";
import { ActivitySessionContext } from "./activity-session";
import { activityLocalDay } from "./activity-time";

interface CallsActivityProps {
  dates: ActivityDates;
  filters: CallFilters;
  refreshTarget: HTMLElement | null;
  coverageTarget: HTMLElement | null;
  tools: string[];
  currentDay: string;
  /** Background query key, excluding the opened call ID. */
  selectionKey: string;
  onSearch(dates: ActivityDates, filters: CallFilters): void;
  onOpenCall(
    call: ActivitySpanIdentity,
    anchor: string,
    toolName: string,
  ): void;
}

/** Group the page's calls by local date, keeping the API's instant ordering. */
function groupCallsByDay(items: AgentCallSummary[]) {
  const groups: { day: string; items: AgentCallSummary[] }[] = [];
  for (const call of items) {
    const day = activityLocalDay(call.startedAt);
    const last = groups[groups.length - 1];
    if (last && last.day === day) last.items.push(call);
    else groups.push({ day, items: [call] });
  }
  return groups;
}

/** Displays the call filters and the paged results for the current Activity selection. */
export function CallsActivity({
  dates,
  filters,
  tools,
  refreshTarget,
  coverageTarget,
  currentDay,
  selectionKey,
  onSearch,
  onOpenCall,
}: CallsActivityProps) {
  const { t } = useTranslation("activity");
  const [searchAttempt, setSearchAttempt] = useState(0);

  function submitSearch(nextDates: ActivityDates, nextFilters: CallFilters) {
    if (
      activityViewKey({ dates: nextDates, filters: nextFilters }) ===
      selectionKey
    ) {
      setSearchAttempt((attempt) => attempt + 1);
    } else {
      onSearch(nextDates, nextFilters);
    }
  }

  return (
    <section aria-label={t("calls.title")} className="min-w-0">
      <ActivityFilters
        dates={dates}
        filters={filters}
        tools={tools}
        today={currentDay}
        queryKey={selectionKey}
        onSearch={submitSearch}
        onClear={() => onSearch(dates, {})}
      />
      <h2
        id="activity-calls-title"
        tabIndex={-1}
        className="sr-only focus:not-sr-only"
      >
        {t("calls.results")}
      </h2>
      <CallsResults
        key={selectionKey}
        dates={dates}
        filters={filters}
        refreshTarget={refreshTarget}
        coverageTarget={coverageTarget}
        selectionKey={selectionKey}
        searchAttempt={searchAttempt}
        onSearch={onSearch}
        onOpenCall={onOpenCall}
      />
    </section>
  );
}

function CallsResults({
  dates,
  filters,
  refreshTarget,
  coverageTarget,
  selectionKey,
  searchAttempt,
  onSearch,
  onOpenCall,
}: Omit<CallsActivityProps, "tools" | "currentDay"> & {
  searchAttempt: number;
}) {
  const { t } = useTranslation("activity");
  const { fromDay, toDay } = dates;
  const { accessKeyId, agentSource, toolName, outcome } = filters;
  const load = useCallback(
    (page: number, pageSize: number, signal: AbortSignal) =>
      getAgentCalls(
        { fromDay, toDay },
        { accessKeyId, agentSource, toolName, outcome },
        page,
        pageSize,
        signal,
      ),
    [fromDay, toDay, accessKeyId, agentSource, toolName, outcome],
  );
  const session = useContext(ActivitySessionContext);
  const pager = useActivityPager(
    selectionKey,
    load,
    session?.positions,
    searchAttempt,
  );
  const { shown, error, loading, retry } = pager;
  const hasFilters = Boolean(accessKeyId || agentSource || toolName || outcome);

  const pagination = shown && (
    <ActivityListPagination
      page={shown.page}
      pageSize={shown.pageSize}
      totalCount={shown.totalCount}
      itemCount={shown.items.length}
      loading={loading}
      onPageChange={pager.go}
      onPageSizeChange={pager.setPageSize}
      error={error}
      errorTitle={t("calls.pageError")}
      onRetry={retry}
    />
  );

  return (
    <>
      <ActivityRefresh
        target={refreshTarget}
        asOf={shown?.asOf}
        pending={loading}
        reload={retry}
      />
      {!shown ? (
        error ? (
          <RequestFeedback
            title={t("calls.loadError")}
            failure={error}
            pending={loading}
            onRetry={retry}
          />
        ) : (
          <ActivityResultsSkeleton label={t("calls.loading")} />
        )
      ) : (
        <section
          aria-labelledby="activity-calls-title"
          aria-busy={loading}
          className="activity-call-results"
        >
          {coverageTarget &&
            createPortal(
              <ActivityCoverageNotice coverage={shown.coverage} />,
              coverageTarget,
            )}
          {shown.items.length === 0 && error && (
            <RequestFeedback
              compact
              stale
              title={t("calls.loadError")}
              failure={error}
              pending={loading}
              onRetry={retry}
            />
          )}
          {shown.items.length > 0 ? (
            <Card className="activity-record-surface gap-0 p-0">
              <ol role="list" className="activity-folios">
                {groupCallsByDay(shown.items).map((group) => (
                  <ActivityDayGroup key={group.day} day={group.day}>
                    {group.items.map((call) => (
                      <ActivityCallRow
                        key={activitySpanKey(call)}
                        call={call}
                        onOpenCall={onOpenCall}
                      />
                    ))}
                  </ActivityDayGroup>
                ))}
              </ol>
              <ActivityRecordPagination>{pagination}</ActivityRecordPagination>
            </Card>
          ) : (
            <ActivityEmpty
              icon={hasFilters ? SlidersHorizontalIcon : HistoryIcon}
              title={
                hasFilters
                  ? t("calls.noMatches")
                  : shown.coverage.status === "complete"
                    ? t("calls.empty")
                    : t("calls.noRecordedCalls")
              }
              description={
                hasFilters
                  ? t("calls.noMatchesDescription")
                  : shown.coverage.status === "complete"
                    ? t("calls.emptyDescription")
                    : undefined
              }
            >
              {hasFilters && (
                <Button
                  type="button"
                  variant="outline"
                  className="min-h-11"
                  onClick={() => onSearch(dates, {})}
                >
                  {t("calls.clearFilters")}
                </Button>
              )}
            </ActivityEmpty>
          )}
        </section>
      )}
    </>
  );
}
