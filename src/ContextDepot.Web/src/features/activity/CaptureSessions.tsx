import { useCallback, useId, useState } from "react";
import { createPortal } from "react-dom";
import { Link, useNavigate } from "react-router";
import { useTranslation } from "react-i18next";
import {
  ArrowRight,
  ChevronRight,
  History,
  Info,
  MessagesSquare,
  Search,
  Settings2,
} from "lucide-react";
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
import {
  ActivityListPagination,
  ActivityRecordPagination,
} from "./ActivityListPagination";
import { activityClock, activityLocalDay } from "./activity-time";
import {
  activityLinkState,
  activityPath,
  recentActivityDates,
  validActivityDates,
} from "./activity-query";
import {
  captureSessions,
  resultFilters,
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
  invalidate,
  open,
}: {
  row: SessionRow;
  invalidate: () => void;
  open: (ref: string) => void;
}) {
  const { t, label, time } = useCaptureText();
  const { i18n } = useTranslation();
  const [row, update] = useState(initial);
  const [expanded, setExpanded] = useState(false);
  const receiveSummary = useCallback(
    (summary: SessionRow) => {
      // The server owns ordering and pagination across days, including the last item on this page.
      if (summary.lastTurnAt !== initial.lastTurnAt) invalidate();
      else update(summary);
    },
    [initial.lastTurnAt, invalidate],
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
              {row.hasUnbound && row.workspaceCount > 0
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
  query,
  today,
  submit,
}: {
  query: SessionQuery;
  today: string;
  submit: (q: SessionQuery) => void;
}) {
  const { t } = useTranslation("activity");
  const { label } = useCaptureText();
  const [draft, set] = useState(query);
  const keyFilter = useActivityKeyFilter(draft.accessKeyId, (accessKeyId) =>
    set({ ...draft, accessKeyId }),
  );
  const range = draft.dates ?? recentActivityDates(today, 1);
  const valid = validActivityDates(range, today);
  const dateError = useId();
  return (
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
            ...resultFilters.map((value) => ({ value, label: label(value) })),
          ]}
          onChange={(v) =>
            set({ ...draft, result: v === "all" ? undefined : v })
          }
        />
        {keyFilter.control}
        <Button type="submit" size="sm">
          <Search />
          {t("calls.search")}
        </Button>
        {(draft.result || draft.source || draft.accessKeyId) && (
          <Button
            type="button"
            variant="ghost"
            onClick={() => {
              const cleared = {
                dates: query.dates,
                page: 1,
                pageSize: query.pageSize,
              };
              set(cleared);
              submit(cleared);
            }}
          >
            {t("calls.clearFilters")}
          </Button>
        )}
      </section>
      {!valid && (
        <p id={dateError} role="alert" className="activity-field-error">
          {t(range.fromDay >= range.toDay ? "dates.reversed" : "dates.invalid")}
        </p>
      )}
      {keyFilter.error}
    </form>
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
  const [selected, select] = useState<string>();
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
    select(undefined);
    invalidate((a) => a + 1);
  }, []);
  useCalendarDayChange(retry);
  const data = error ? undefined : response;
  const page = data?.data;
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
          select(undefined);
          refresh((a) => a + 1);
        }}
      />
      {data?.enabled !== false && (
        <Filters query={query} today={today} submit={submit} />
      )}
      {error ? (
        <RequestFeedback title={t("error")} failure={error} onRetry={retry} />
      ) : !data ? (
        <ActivityResultsSkeleton captures label={t("loading")} />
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
                        open={select}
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
          <p className="capture-note">
            <Info aria-hidden="true" />
            {t("scope", { hours: data.retentionHours })}
          </p>
          {selected && (
            <ActivityDetailSheet
              heading={t("turnDetails")}
              onClose={() => select(undefined)}
            >
              <CaptureDetail
                target={selected}
                invalidate={retry}
                onRelated={openRelated}
              />
            </ActivityDetailSheet>
          )}
        </>
      )}
    </section>
  );
}
