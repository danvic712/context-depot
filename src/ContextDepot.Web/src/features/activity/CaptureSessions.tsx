import { useEffect, useCallback, useId, useState } from "react";
import { CaptureQuality, QualityFilters } from "./CaptureQuality";
import { createPortal } from "react-dom";
import {
  activityReturn,
  clearActivityReturn,
  hasActivityReturn,
  ReviewOrigin,
  type RoundPosition,
} from "./capture-return";
import { Link, useNavigate, useLocation } from "react-router";
import { useTranslation } from "react-i18next";
import {
  ArrowRight,
  ChevronRight,
  History,
  RotateCcw,
  MessagesSquare,
  Search,
  Settings2,
} from "lucide-react";
import { Skeleton } from "@/components/ui/skeleton";
import { Button } from "@/components/ui/button";
import { ActivityEmpty } from "./ActivityEmpty";
import { ActivityRefresh } from "./ActivityRefresh";
import { CaptureBadge } from "./CaptureBadge";
import {
  ActivityAvailabilityStatusSkeleton,
  ActivityResultsSkeleton,
} from "./activity-skeletons";
import { AppSelect } from "@/components/ui/AppSelect";
import { Card } from "@/components/ui/card";
import {
  Collapsible,
  CollapsibleContent,
  CollapsibleTrigger,
} from "@/components/ui/collapsible";
import { ActivityDetailSheet } from "./ActivityDetailSheet";
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import { useRequestResource } from "@/hooks/use-request-resource";
import { useCalendarDayChange } from "@/hooks/use-calendar-day-change";
import { useActivityKeyFilter } from "./use-activity-key-filter";
import { ActivityDateFilter } from "./ActivityDateFilter";
import { ActivityDayGroup } from "./ActivityDayGroup";
import { ActivityListPagination } from "./ActivityListPagination";
import { ActivityRecordPagination } from "./ActivityPaginationLayout";
import { activityClock, activityLocalDay } from "./activity-time";
import {
  activityLinkState,
  activityPath,
  recentActivityDates,
  validActivityDates,
} from "./activity-query";
import {
  captureSessions,
  sameSessionTotals,
  resultFilters,
  type QualityPage,
  type SessionRow,
  type SessionQuery,
} from "./capture-api";
import { useCaptureText } from "./use-capture-text";
import { CaptureDetail, CaptureRounds } from "./CaptureDetail";

const sourceNames = new Map([
  ["codex", "Codex"],
  ["pi", "Pi"],
  ["thinkrail", "ThinkRail"],
]);

function SessionLine({
  row: initial,
  restored,
  invalidate,
  open,
}: {
  row: SessionRow;
  invalidate: () => void;
  restored?: ReturnType<typeof activityReturn>;
  open: (ref: string, position: RoundPosition) => void;
}) {
  const { t, label, time } = useCaptureText();
  const { i18n } = useTranslation();
  const [row, update] = useState(initial);
  const [expanded, setExpanded] = useState(!!restored);
  const receiveSummary = useCallback(
    (summary: SessionRow) => {
      // The server owns ordering and pagination across days, including the last item on this page.
      if (!sameSessionTotals(initial, summary)) invalidate();
      else {
        update(summary);
        if (restored) window.scrollTo?.(0, restored.scroll);
      }
    },
    [initial, invalidate, restored],
  );
  const exceptional = row.counts.filter(
    ([key]) =>
      ![
        "created",
        "reuseOnly",
        "reuseWithExclusions",
        "noneAccepted",
        "empty",
        "noEligible",
        "protected",
        "expired",
        "noMatch",
        "ambiguous",
      ].includes(key),
  );
  const primary = row.createdCount
    ? "created"
    : row.counts.length === 1
      ? row.counts[0][0]
      : exceptional.length
        ? undefined
        : "noCreated";
  const showCounts = row.createdCount > 0 || exceptional.length === 0;
  const reused =
    showCounts && row.reusedCount
      ? t("reusedCount", { count: row.reusedCount })
      : undefined;
  const excluded =
    showCounts && row.exclusionCount
      ? t("excluded", { count: row.exclusionCount })
      : undefined;
  let primaryText;
  if (primary === "created")
    primaryText = t("added", { count: row.createdCount });
  if (primary === "noneAccepted") primaryText = excluded;
  if (primary === "reuseOnly") primaryText = reused;
  const awaiting = row.counts.find(
    ([status]) => status === "awaitingWorkspace",
  )?.[1];
  const source = sourceNames.get(row.source) ?? label("unknown");
  return (
    <li className="activity-trace-entry capture-session">
      <Collapsible open={expanded} onOpenChange={setExpanded}>
        <CollapsibleTrigger className="activity-trace-row capture-session-trigger">
          <time
            className="activity-entry-time"
            dateTime={row.lastTurnAt}
            title={time(row.lastTurnAt)}
          >
            {activityClock(row.lastTurnAt, i18n.language)}
          </time>
          <span
            aria-hidden="true"
            className="activity-trace-marker"
            data-tone={row.createdCount ? "ok" : undefined}
          />
          <span className="capture-identity">
            <strong>
              {row.workspaceCount > 1
                ? t("multiple")
                : (row.workspaceLabel ?? t("unbound"))}
              {row.hasUnbound && row.workspaceCount > 0 && !awaiting
                ? " · " + t("unbound")
                : ""}
            </strong>
            <span className="capture-meta">
              {source}
              <span aria-hidden="true">·</span>
              <MessagesSquare aria-hidden="true" />
              {t(row.turnCount === 1 ? "singleTurn" : "turns", {
                count: row.turnCount,
              })}
              {row.focusTurnRef && (
                <span className="text-primary">
                  {" "}
                  · {t("qMatches", { n: row.matchedTurnCount })}
                </span>
              )}
            </span>
          </span>
          <span className="capture-session-outcomes">
            {primary && (
              <CaptureBadge status={primary}>{primaryText}</CaptureBadge>
            )}
            {row.counts.length > 1 &&
              exceptional.map(([key, n]) => (
                <CaptureBadge key={key} status={key}>
                  {label(key)} · {n}
                </CaptureBadge>
              ))}
            {reused && primary !== "reuseOnly" && <span>{reused}</span>}
            {excluded && primary !== "noneAccepted" && <span>{excluded}</span>}
            {!expanded && row.reason && row.reason !== primary && (
              <span>{label(row.reason)}</span>
            )}
          </span>
          <ChevronRight aria-hidden="true" className="capture-chevron" />
        </CollapsibleTrigger>
        <CollapsibleContent className="activity-disclosure" inert={!expanded}>
          <section className="capture-expansion">
            <CaptureRounds
              sessionRef={initial.sessionRef}
              focus={restored?.turn ?? initial.focusTurnRef}
              initialPosition={restored?.position}
              onOpen={open}
              onSummary={receiveSummary}
              invalidate={invalidate}
            />
          </section>
        </CollapsibleContent>
      </Collapsible>
    </li>
  );
}

function Filters({
  data,
  retry,
  query,
  today,
  submit,
}: {
  data?: QualityPage;
  retry: () => void;
  query: SessionQuery;
  today: string;
  submit: (q: SessionQuery) => void;
}) {
  const { t } = useTranslation("activity");
  const { label } = useCaptureText();
  const [draft, set] = useState(query);
  const [open, toggle] = useState(false);
  const dirty = JSON.stringify(query) !== JSON.stringify(draft);
  const keyFilter = useActivityKeyFilter(draft.accessKeyId, (accessKeyId) =>
    set({ ...draft, accessKeyId }),
  );
  const range = draft.dates ?? recentActivityDates(today, 1);
  const valid = validActivityDates(range, today);
  const dateError = useId();
  return (
    <>
      <form
        className="activity-query"
        onSubmit={(e) => {
          e.preventDefault();
          if (valid) submit({ ...draft, dates: range, page: 1 });
        }}
      >
        <section className="activity-filter-row">
          <ActivityDateFilter
            dates={range}
            today={today}
            errorId={valid ? undefined : dateError}
            onChange={(dates) => set({ ...draft, dates })}
          />
          <AppSelect
            className="activity-filter-control"
            contentPosition="popper"
            label={t("calls.agentSource")}
            value={draft.source ?? "all"}
            options={[
              { value: "all", label: t("capture.source") },
              ...["codex", "pi", "thinkrail", "unknown"].map((value) => ({
                value,
                label: sourceNames.get(value) ?? t("calls.unknownSource"),
              })),
            ]}
            onChange={(v) =>
              set({ ...draft, source: v === "all" ? undefined : v })
            }
          />
          <AppSelect
            className="activity-filter-control"
            contentPosition="popper"
            label={t("calls.outcome")}
            value={draft.result ?? "all"}
            options={[
              { value: "all", label: t("calls.allOutcomes") },
              ...resultFilters
                .filter((x) => data?.quality || x !== "hasReused")
                .map((value) => ({ value, label: label(value) })),
            ]}
            onChange={(v) =>
              set({ ...draft, result: v === "all" ? undefined : v })
            }
          />
          {keyFilter.control}
          {data?.quality && (
            <QualityFilters
              draft={draft}
              set={set}
              open={open}
              toggle={toggle}
            />
          )}
          <section className="capture-query-actions">
            <Button type="submit" size="sm">
              <Search />
              {t("calls.search")}
            </Button>
            {(draft.result ||
              draft.source ||
              draft.accessKeyId ||
              draft.workspaceId ||
              draft.unboundOnly ||
              draft.reason?.length ||
              dirty) && (
              <Button
                type="button"
                variant="ghost"
                size={data?.quality ? "icon" : "default"}
                title={dirty ? t("capture.qReset") : t("calls.clearFilters")}
                onClick={() => {
                  if (dirty && data?.quality) {
                    set(query);
                    return;
                  }
                  const cleared = {
                    dates: query.dates,
                    page: 1,
                    pageSize: query.pageSize,
                  };
                  set(cleared);
                  submit(cleared);
                }}
              >
                {data?.quality ? (
                  <>
                    <RotateCcw />
                    <span className="sr-only">
                      {dirty ? t("capture.qReset") : t("calls.clearFilters")}
                    </span>
                  </>
                ) : (
                  t("calls.clearFilters")
                )}
              </Button>
            )}
          </section>
        </section>
        {!valid && (
          <p id={dateError} role="alert" className="activity-field-error">
            {t(
              range.fromDay >= range.toDay ? "dates.reversed" : "dates.invalid",
            )}
          </p>
        )}
        {keyFilter.error}
      </form>
      {data?.quality && (
        <CaptureQuality
          data={data}
          query={query}
          submit={submit}
          dirty={dirty}
          all={() => toggle(true)}
          retry={retry}
        />
      )}
    </>
  );
}

/** The capture timeline does not depend on call collection or its availability endpoint. */
export function CaptureSessions({
  currentDay,
  statusTarget,
  refreshTarget,
  query,
  submit,
}: {
  currentDay?: string;
  statusTarget: HTMLElement | null;
  refreshTarget: HTMLElement | null;
  query: SessionQuery;
  submit: (q: SessionQuery) => void;
}) {
  const { t } = useCaptureText();
  const [attempt, refresh] = useState(0);
  // Changing the key discards rows on invalidation. Manual refresh only changes the attempt.
  const [revision, invalidate] = useState(0);
  const location = useLocation();
  const [restored, restore] = useState(() => activityReturn(location.key));
  const [lost, setLost] = useState(
    () => hasActivityReturn(location.key) && !restored,
  );
  const [selected, select] = useState(restored?.turn);
  const [origin, setOrigin] = useState(restored?.position);
  const navigate = useNavigate();
  const load = useCallback(
    (signal: AbortSignal) => captureSessions(query, signal),
    [query],
  );
  const {
    data: response,
    pending,
    error,
  } = useRequestResource(JSON.stringify([query, revision]), attempt, load);
  const retry = useCallback(() => {
    if (hasActivityReturn(location.key)) setLost(true);
    clearActivityReturn(location.key);
    restore(undefined);
    select(undefined);
    invalidate((a) => a + 1);
  }, [location.key]);
  useCalendarDayChange(retry);
  const data = error ? undefined : response;
  const page = data?.data;
  // Reordering can change the row index. Only the authenticated focus lookup confirms membership.
  const position = restored?.position;
  const candidates = page?.items.filter(
    (row) =>
      row.lastTurnAt === position?.lastTurnAt &&
      row.source === position?.source,
  );
  const returnRow =
    candidates?.length === 1
      ? candidates[0]
      : position?.row !== undefined
        ? page?.items[position.row]
        : undefined;
  useEffect(() => {
    if (!selected || data?.enabled === false) {
      clearActivityReturn(location.key);
    } else if (page && restored && !restored.position) {
      window.scrollTo?.(0, restored.scroll);
    }
  }, [location.key, selected, restored, page, data?.enabled]);
  const [localDay] = useState(() => activityLocalDay(new Date().toISOString()));
  const today = data?.currentDay ?? currentDay ?? localDay;
  const dates = query.dates ?? recentActivityDates(today, 1);
  const grouped = new Map<string, SessionRow[]>();
  for (const row of page?.items ?? []) {
    const day = activityLocalDay(row.lastTurnAt);
    const group = grouped.get(day) ?? [];
    group.push(row);
    grouped.set(day, group);
  }
  const openRelated = () =>
    void navigate(activityPath, {
      state: {
        captureQuery: query,
        ...activityLinkState({
          dates,
          filters: {
            toolName: "session_capture",
            accessKeyId: query.accessKeyId,
          },
        }),
      },
    });
  return (
    <section aria-busy={pending} className="capture-panel">
      {statusTarget &&
        createPortal(
          <span className="activity-collect" data-active={data?.enabled}>
            {data ? (
              <>
                <span className="activity-collect-dot" aria-hidden="true" />
                {t(data.enabled ? "enabled" : "disabled")}
              </>
            ) : (
              pending && <ActivityAvailabilityStatusSkeleton />
            )}
            <Link to="/settings#session-memory">
              <Settings2 aria-hidden="true" className="size-3.5" />
              {t("settings")}
            </Link>
          </span>,
          statusTarget,
        )}
      <ActivityRefresh
        target={refreshTarget}
        asOf={data?.asOf}
        pending={pending}
        reload={() => {
          restore(undefined);
          select(undefined);
          refresh((a) => a + 1);
        }}
      />
      {data?.enabled !== false && (
        <Filters
          data={data}
          retry={retry}
          query={query}
          today={today}
          submit={submit}
        />
      )}
      {lost && <p role="status">{t("qLost")}</p>}
      {data?.enabled &&
      !data.quality &&
      (query.workspaceId ||
        query.unboundOnly ||
        query.reason?.length ||
        query.result === "hasReused") ? (
        <p role="alert">{t("qLegacy")}</p>
      ) : error ? (
        <RequestFeedback title={t("error")} failure={error} onRetry={retry} />
      ) : !data ? (
        <>
          <section
            aria-hidden="true"
            className="capture-quality hidden border bg-card p-5 sm:block"
          >
            <Skeleton className="h-5 w-36" />
            <section className="my-5 grid grid-cols-5 gap-8">
              {[0, 1, 2, 3, 4].map((i) => (
                <Skeleton key={i} className="h-12" />
              ))}
            </section>
            <Skeleton className="h-16" />
          </section>
          <ActivityResultsSkeleton captures label={t("loading")} />
        </>
      ) : !page ? (
        <ActivityEmpty
          icon={History}
          title={t("disabled")}
          description={t("enableHint")}
        >
          <Button asChild variant="outline">
            <Link to="/settings#session-memory">{t("settings")}</Link>
          </Button>
        </ActivityEmpty>
      ) : (
        <>
          {query.result === "noCreated" && (
            <p className="text-sm">{t("noCreatedHint")}</p>
          )}
          {page.items.length ? (
            <Card className="activity-record-surface gap-0 p-0">
              <ol role="list" className="activity-folios">
                {[...grouped].map(([day, rows]) => (
                  <ActivityDayGroup key={day} day={day}>
                    {rows.map((row) => (
                      <SessionLine
                        key={JSON.stringify([data.asOf, row.sessionRef])}
                        row={row}
                        restored={returnRow === row ? restored : undefined}
                        open={(ref, position) => {
                          setLost(false);
                          setOrigin({
                            ...position,
                            row: page.items.indexOf(row),
                            lastTurnAt: row.lastTurnAt,
                            source: row.source,
                          });
                          select(ref);
                        }}
                        invalidate={retry}
                      />
                    ))}
                  </ActivityDayGroup>
                ))}
              </ol>
              <ActivityRecordPagination>
                <ActivityListPagination
                  page={page.page}
                  pageSize={page.pageSize}
                  totalCount={page.totalCount}
                  itemCount={page.items.length}
                  loading={pending}
                  errorTitle={t("error")}
                  onRetry={retry}
                  onPageChange={(page) => submit({ ...query, dates, page })}
                  onPageSizeChange={(pageSize) =>
                    submit({ ...query, dates, pageSize, page: 1 })
                  }
                />
              </ActivityRecordPagination>
            </Card>
          ) : (
            <ActivityEmpty
              icon={History}
              title={t("emptyTitle")}
              description={t("none")}
            >
              {page.page > 1 && (
                <Button
                  variant="outline"
                  onClick={() => submit({ ...query, dates, page: 1 })}
                >
                  {t("firstPage")}
                </Button>
              )}
              <section className="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
                <Button
                  variant="link"
                  className="min-h-11 px-0"
                  onClick={openRelated}
                >
                  {t("related")} <ArrowRight aria-hidden="true" />
                </Button>
                <span>{t("hint")}</span>
              </section>
            </ActivityEmpty>
          )}
          {selected && (
            <ReviewOrigin value={origin}>
              <ActivityDetailSheet
                heading={t("turnDetails")}
                onClose={() => {
                  clearActivityReturn(location.key);
                  restore(undefined);
                  select(undefined);
                }}
              >
                <CaptureDetail
                  target={selected}
                  invalidate={retry}
                  onRelated={openRelated}
                />
              </ActivityDetailSheet>
            </ReviewOrigin>
          )}
        </>
      )}
    </section>
  );
}
