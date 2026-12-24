import { useCallback, useState } from "react";
import { Link, useNavigate } from "react-router";
import { useTranslation } from "react-i18next";
import { ChevronRight, RefreshCw, Search } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Badge } from "@/components/ui/badge";
import { AppSelect } from "@/components/ui/AppSelect";
import { Card } from "@/components/ui/card";
import {
  Collapsible,
  CollapsibleContent,
  CollapsibleTrigger,
} from "@/components/ui/collapsible";
import {
  Sheet,
  SheetContent,
  SheetHeader,
  SheetTitle,
} from "@/components/ui/sheet";
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import { useRequestResource } from "@/hooks/use-request-resource";
import { useCalendarDayChange } from "@/hooks/use-calendar-day-change";
import { getAccessKeys } from "@/features/settings/settings-api";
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
  shiftCalendarDay,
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

function SessionLine({
  row,
  open,
}: {
  row: SessionRow;
  open: (ref: string) => void;
}) {
  const { t, label, time } = useCaptureText();
  const { i18n } = useTranslation();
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
  const summary =
    row.counts.length === 1
      ? label(row.counts[0][0])
      : row.createdCount
        ? t("added", { count: row.createdCount })
        : !exceptional.length
          ? t("noCreated")
          : null;
  return (
    <li className="relative min-w-0 border-b py-2 ps-4 last:border-none before:absolute before:start-0 before:top-7 before:size-2 before:rounded-full before:bg-primary">
      <Collapsible>
        <CollapsibleTrigger className="group flex min-h-11 w-full flex-wrap items-center gap-3 rounded px-1 text-start hover:bg-muted/50 focus-visible:ring-2">
          <time title={time(row.lastTurnAt)} className="text-sm tabular-nums">
            {activityClock(row.lastTurnAt, i18n.language)}
          </time>
          <ChevronRight
            aria-hidden="true"
            className="size-4 group-data-[state=open]:rotate-90"
          />
          <strong className="min-w-0 text-sm [overflow-wrap:anywhere]">
            {{ codex: "Codex", pi: "Pi", thinkrail: "ThinkRail" }[row.source] ??
              row.source}{" "}
            ·{" "}
            {row.workspaceCount > 1
              ? t("multiple")
              : (row.workspaceLabel ?? t("unbound"))}
            {row.hasUnbound && row.workspaceCount > 0
              ? " · " + t("unbound")
              : ""}
          </strong>
          <span className="text-sm text-muted-foreground">
            {t("turns", { count: row.turnCount })}
          </span>
          {summary && <Badge variant="secondary">{summary}</Badge>}
          {row.counts.length > 1 &&
            exceptional.map(([key, n]) => (
              <Badge key={key} variant="outline">
                {label(key)} · {n}
              </Badge>
            ))}
          {row.createdCount > 0 && row.counts.length === 1 && (
            <span className="text-xs">
              {t("added", { count: row.createdCount })}
            </span>
          )}
          {row.reusedCount > 0 && (
            <span className="text-xs">
              {t("reusedCount", { count: row.reusedCount })}
            </span>
          )}
          {row.exclusionCount > 0 &&
            !(
              row.counts.length === 1 && row.counts[0]?.[0] === "noneAccepted"
            ) && (
              <span className="text-xs">
                {t("excluded", { count: row.exclusionCount })}
              </span>
            )}
        </CollapsibleTrigger>
        <CollapsibleContent className="py-2">
          <CaptureRounds sessionRef={row.sessionRef} onOpen={open} />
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
  const keys = useRequestResource("activity-capture-keys", 0, getAccessKeys);
  const range = draft.dates ?? recentActivityDates(today, 1);
  const valid = validActivityDates(range, today);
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
          dates={{ ...range, toDay: shiftCalendarDay(range.toDay, -1) }}
          today={today}
          onChange={(d) =>
            set({
              ...draft,
              dates: { ...d, toDay: shiftCalendarDay(d.toDay, 1) },
            })
          }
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
              label: value === "unknown" ? t("calls.unknownSource") : value,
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
        <AppSelect
          className="activity-filter-control"
          contentPosition="popper"
          label={t("calls.accessKey")}
          value={draft.accessKeyId ?? "all"}
          options={[
            { value: "all", label: t("calls.allKeys") },
            ...(keys.data?.items ?? []).map((k) => ({
              value: k.id,
              label: k.name,
            })),
          ]}
          onChange={(v) =>
            set({ ...draft, accessKeyId: v === "all" ? undefined : v })
          }
        />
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
      {!valid && <p role="alert">{t("dates.invalid")}</p>}
      {keys.error && <p role="alert">{t("capture.error")}</p>}
    </form>
  );
}

/** The capture timeline does not depend on call collection or its availability endpoint. */
export function CaptureSessions({
  query,
  submit,
}: {
  query: SessionQuery;
  submit: (q: SessionQuery) => void;
}) {
  const { t, time } = useCaptureText();
  const [attempt, refresh] = useState(0);
  const [selected, select] = useState<string>();
  const navigate = useNavigate();
  const load = useCallback(
    (signal: AbortSignal) => captureSessions(query, signal),
    [query],
  );
  const { data, pending, error } = useRequestResource(
    JSON.stringify([query, attempt]),
    attempt,
    load,
  );
  function retry() {
    select(undefined);
    refresh((a) => a + 1);
  }
  useCalendarDayChange(retry);
  if (error)
    return (
      <RequestFeedback title={t("error")} failure={error} onRetry={retry} />
    );
  if (!data) return <p role="status">…</p>;
  const page = data.data;
  const dates = query.dates ?? recentActivityDates(data.currentDay, 1);
  const grouped = new Map<string, SessionRow[]>();
  for (const row of page?.items ?? []) {
    const day = activityLocalDay(row.lastTurnAt);
    const group = grouped.get(day) ?? [];
    group.push(row);
    grouped.set(day, group);
  }
  const related = (
    <section className="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
      <Button
        variant="link"
        className="min-h-11 px-0"
        onClick={() =>
          void navigate(activityPath, {
            state: activityLinkState({
              dates,
              filters: {
                toolName: "session_capture",
                accessKeyId: query.accessKeyId,
              },
            }),
          })
        }
      >
        {t("related")}
      </Button>
      {t("hint")}
    </section>
  );
  return (
    <section className="space-y-4">
      <header className="flex flex-wrap items-center gap-3 text-sm text-muted-foreground">
        <Link to="/settings#session-memory">
          {t(data.enabled ? "enabled" : "disabled")}
        </Link>
        {data.enabled && (
          <span>{t("scope", { hours: data.retentionHours })}</span>
        )}
        <time className="ms-auto">{time(data.asOf)}</time>
        <Button className="min-h-11" variant="ghost" onClick={retry}>
          <RefreshCw />
          {t("refresh")}
        </Button>
      </header>
      {page && (
        <>
          <Filters query={query} today={data.currentDay} submit={submit} />
          {query.result === "noCreated" && (
            <p className="text-sm">{t("noCreatedHint")}</p>
          )}
          <Card className="activity-record-surface gap-0 p-0">
            {page.items.length ? (
              <ol role="list" className="activity-folios">
                {[...grouped].map(([day, rows]) => (
                  <ActivityDayGroup key={day} day={day}>
                    {rows.map((row) => (
                      <SessionLine
                        key={row.sessionRef}
                        row={row}
                        open={select}
                      />
                    ))}
                  </ActivityDayGroup>
                ))}
              </ol>
            ) : (
              <section className="p-5">
                <p>{t("none")}</p>
                {related}
              </section>
            )}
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
          {selected && (
            <Sheet
              open
              onOpenChange={(yes) => {
                if (!yes) select(undefined);
              }}
            >
              <SheetContent
                aria-describedby={undefined}
                className="w-full overflow-auto p-5 sm:max-w-lg"
              >
                <SheetHeader>
                  <SheetTitle>{t("sessions")}</SheetTitle>
                </SheetHeader>
                <CaptureDetail target={selected} />
                {related}
              </SheetContent>
            </Sheet>
          )}
        </>
      )}
    </section>
  );
}
