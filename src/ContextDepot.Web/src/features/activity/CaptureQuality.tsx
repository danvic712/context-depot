import { useState } from "react";
import {
  Activity,
  ChartNoAxesColumn,
  ChevronRight,
  ChevronDown,
  Check,
  X,
  CircleCheck,
  CopyCheck,
  CircleMinus,
  CircleAlert,
} from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import {
  Collapsible,
  CollapsibleContent,
  CollapsibleTrigger,
} from "@/components/ui/collapsible";
import { Checkbox } from "@/components/ui/checkbox";
import {
  Popover,
  PopoverTrigger,
  PopoverContent,
} from "@/components/ui/popover";
import { AppSelect } from "@/components/ui/AppSelect";
import { useSearchWorkspaces } from "../knowledge/use-knowledge-search";
import {
  reasonCodes,
  type SessionQuery,
  type QualityPage,
} from "./capture-api";
import { useCaptureText } from "./use-capture-text";

type Editor = { draft: SessionQuery; set: (draft: SessionQuery) => void };
/** Only request managed workspaces when the server supports scope filtering. */
export function QualityFilters({
  draft,
  set,
  open,
  toggle,
}: Editor & { open: boolean; toggle: (v: boolean) => void }) {
  const { t, label } = useCaptureText();
  const [attempt, retry] = useState(0);
  const spaces = useSearchWorkspaces(attempt);
  const [choices, choose] = useState<string[]>();
  const current = choices ?? draft.reason ?? [];
  return (
    <>
      <AppSelect
        className="activity-filter-control"
        contentPosition="popper"
        label={t("space")}
        value={draft.unboundOnly ? "unbound" : (draft.workspaceId ?? "all")}
        options={[
          { value: "all", label: t("qSpaces") },
          { value: "unbound", label: t("unbound") },
          ...(spaces.data ?? []).map((s) => ({ value: s.id, label: s.path })),
        ]}
        onChange={(v) =>
          set({
            ...draft,
            workspaceId: ["all", "unbound"].includes(v) ? undefined : v,
            unboundOnly: v === "unbound" || undefined,
          })
        }
      />
      {spaces.error && (
        <Button
          type="button"
          variant="ghost"
          onClick={() => retry((a) => a + 1)}
        >
          {t("refresh")}
        </Button>
      )}
      <Popover
        open={open}
        onOpenChange={(v) => {
          choose(undefined);
          toggle(v);
        }}
      >
        <PopoverTrigger asChild>
          <Button type="button" variant="outline" size="sm">
            {t("qFilter")}
            {draft.reason?.length ? " · " + draft.reason.length : ""}
            <ChevronDown />
          </Button>
        </PopoverTrigger>
        <PopoverContent
          align="end"
          className="flex max-h-[min(32rem,var(--radix-popover-content-available-height))] flex-col gap-2 p-2"
        >
          <strong className="px-2 text-sm">{t("qFilter")}</strong>
          <section className="overflow-y-auto">
            {(["skipped", "rejected", "turn"] as const).map((group, i) => (
              <fieldset key={group} className="py-1">
                <legend className="px-2 text-xs text-muted-foreground">
                  {t(
                    (["qSkippedGroup", "qRejectedGroup", "qTurn"] as const)[i],
                  )}
                </legend>
                {reasonCodes
                  .filter((x) => x.startsWith(group + "."))
                  .map((code) => (
                    <label
                      key={code}
                      className="flex min-h-11 cursor-pointer items-center gap-2 rounded-md px-2 text-sm hover:bg-muted has-[[data-state=checked]]:bg-muted"
                    >
                      <Checkbox
                        checked={current.includes(code)}
                        onCheckedChange={(v) =>
                          choose(
                            v
                              ? [...current, code]
                              : current.filter((x) => x !== code),
                          )
                        }
                      />
                      {label(code.split(".")[1])}
                    </label>
                  ))}
              </fieldset>
            ))}
          </section>
          <footer className="flex justify-between border-t pt-2">
            <Button type="button" variant="ghost" onClick={() => choose([])}>
              {t("qClear")}
            </Button>
            <Button
              type="button"
              onClick={() => {
                set({ ...draft, reason: current.length ? current : undefined });
                choose(undefined);
                toggle(false);
              }}
            >
              {t("qDone")}
            </Button>
          </footer>
        </PopoverContent>
      </Popover>
    </>
  );
}

let collapsed: boolean | undefined;
/** Result shortcuts preserve the date, source, key and workspace. */
export function CaptureQuality({
  data,
  query,
  submit,
  dirty,
  all,
  retry,
}: {
  data: QualityPage;
  query: SessionQuery;
  submit: (q: SessionQuery) => void;
  dirty: boolean;
  all: () => void;
  retry: () => void;
}) {
  const { t, label } = useCaptureText();
  const [fold, change] = useState(
    () =>
      collapsed ??
      (typeof window.matchMedia === "function" &&
        window.matchMedia("(max-width: 640px)").matches),
  );
  const o = data.overview;
  const routing = o?.routing;
  const rate = (n: number, total: number) =>
    total
      ? n + "/" + total + " (" + ((100 * n) / total).toFixed(1) + "%)"
      : "—";
  const apply = (result?: string, reason?: string[]) =>
    submit({
      ...query,
      page: 1,
      result,
      reason: reason?.length ? reason : undefined,
    });
  const metrics = o
    ? ([
        [Activity, "qTotal", undefined, o.turnCount, o.sessionCount, true],
        [
          CircleCheck,
          "qCreated",
          "hasCreated",
          o.created.turns,
          o.created.count,
          false,
        ],
        [
          CopyCheck,
          "hasReused",
          "hasReused",
          o.reused.turns,
          o.reused.count,
          false,
        ],
        [
          CircleMinus,
          "qSkipped",
          "hasExclusions",
          o.excluded.turns,
          o.excluded.count,
          false,
        ],
        [
          CircleAlert,
          "qFailed",
          "failed",
          o.failed.turns,
          o.failed.count,
          true,
        ],
      ] as const)
    : [];
  return (
    <>
      {o ? (
        <Collapsible
          asChild
          open={!fold}
          onOpenChange={(open) => {
            collapsed = !open;
            change(!open);
          }}
        >
          <Card className="capture-quality mb-4 gap-0 px-4 py-2 text-sm shadow-none sm:px-5">
            <CollapsibleTrigger asChild>
              <Button
                type="button"
                variant="ghost"
                className="min-h-11 w-full justify-start gap-2 px-0 text-left text-[15px] font-semibold hover:bg-transparent dark:hover:bg-transparent hover:text-primary has-[>svg]:px-0"
              >
                <ChartNoAxesColumn className="size-[18px] text-primary" />
                {t("quality")}
                {fold && (
                  <span className="text-xs font-normal text-muted-foreground">
                    {t("qTotal")} · {o.turnCount}
                  </span>
                )}
                <ChevronDown
                  className={
                    "ms-auto size-4 text-muted-foreground motion-safe:transition-transform " +
                    (fold ? "" : "rotate-180")
                  }
                />
              </Button>
            </CollapsibleTrigger>
            <CollapsibleContent className="activity-disclosure">
              {routing && (
                <section className="flex flex-wrap items-center gap-3 py-2 text-sm">
                  <span>
                    {t("firstRate")} {rate(routing.first, routing.eligible)}
                  </span>
                  <span>
                    {t("currentRate")} {rate(routing.current, routing.eligible)}
                  </span>
                  <span>
                    {t("recoveryRate")}{" "}
                    {rate(routing.recovered, routing.finished)}
                  </span>
                  <Button
                    type="button"
                    variant="outline"
                    size="sm"
                    disabled={dirty || !routing.waiting}
                    onClick={() => apply("awaitingWorkspace")}
                  >
                    {t("awaitingWorkspace")} · {routing.waiting}
                  </Button>
                </section>
              )}
              <p className="mb-1 text-xs text-muted-foreground">
                {t("qScope")}
              </p>
              <section
                aria-label={t("qScope")}

                className="quality-metrics"
              >
                {metrics.map(([Icon, key, result, count, items, sessions]) => (
                  <Button
                    variant="ghost"
                    type="button"
                    key={key}
                    disabled={dirty}
                    className="h-auto justify-start whitespace-normal font-normal hover:bg-transparent dark:hover:bg-transparent"
                    data-metric={result ?? "total"}
                    aria-pressed={!!result && query.result === result}
                    onClick={() => apply(result)}
                  >
                    <span className="flex items-center gap-2 text-[13px] text-muted-foreground">
                      <Icon className="size-4 shrink-0" />
                      {t(key)}
                    </span>
                    <span className="flex flex-wrap items-baseline gap-x-2 tabular-nums">
                      <strong
                        className={
                          result === "failed" && count
                            ? "text-destructive"
                            : result === "hasCreated"
                              ? "text-primary"
                              : ""
                        }
                      >
                        {count}
                      </strong>
                      {result && (
                        <small className="text-xs text-muted-foreground">
                          {t(sessions ? "qSessions" : "qItems", { n: items })}
                        </small>
                      )}
                    </span>
                  </Button>
                ))}
              </section>
              <header className="flex flex-wrap items-center gap-x-3 border-t pt-1">
                <strong className="font-semibold">{t("qReasons")}</strong>
                <small className="hidden text-xs text-muted-foreground sm:block">
                  {t("qHelp")}
                </small>
                <Button
                  type="button"
                  variant="link"
                  size="sm"
                  className="ms-auto px-0 text-xs"
                  onClick={all}
                >
                  {t("qAll")}
                  <ChevronRight className="size-3.5" />
                </Button>
              </header>
              <section className="quality-reasons">
                {!o.reasons.length && (
                  <small className="col-span-full py-2 text-muted-foreground">
                    {t("qNone")}
                  </small>
                )}
                {o.reasons.slice(0, 6).map(({ code, count }) => (
                  <Button
                    variant="ghost"
                    type="button"
                    key={code}
                    aria-pressed={query.reason?.includes(code) ?? false}
                    disabled={dirty}
                    onClick={() => apply(undefined, [code])}
                    className="h-auto min-h-11 justify-start gap-3 whitespace-normal font-normal text-left text-[13px] hover:text-primary sm:min-h-9 aria-pressed:font-semibold aria-pressed:text-primary"
                  >
                    <span className="flex w-[43%] items-center gap-1">
                      {label(code.split(".")[1])}
                      {query.reason?.includes(code) && (
                        <Check className="size-3" />
                      )}
                    </span>
                    <span className="h-1.5 flex-1 rounded bg-muted">
                      <span
                        className="block h-full rounded bg-primary/70"
                        style={{
                          width: (100 * count) / o.reasons[0].count + "%",
                        }}
                      />
                    </span>
                    <b className="min-w-5 text-right font-semibold tabular-nums">
                      {count}
                    </b>
                  </Button>
                ))}
              </section>
            </CollapsibleContent>
          </Card>
        </Collapsible>
      ) : (
        <Button variant="outline" onClick={retry}>
          {t("qRetry")}
        </Button>
      )}
      {!!(query.result || query.reason?.length) && (
        <section
          className="quality-selection mb-4 flex flex-wrap items-center gap-2 text-sm"
          aria-live="polite"
        >
          <strong className="me-1 text-xs font-medium text-muted-foreground">
            {t("qMatches", { n: data.matchedTurnCount })}
          </strong>
          {query.result && (
            <Button
              size="sm"
              variant="secondary"
              disabled={dirty}
              onClick={() => apply(undefined, query.reason)}
            >
              {label(query.result)}
              <X />
            </Button>
          )}
          {query.reason?.map((code) => (
            <Button
              key={code}
              size="sm"
              variant="secondary"
              disabled={dirty}
              onClick={() =>
                apply(
                  query.result,
                  query.reason?.filter((x) => x !== code),
                )
              }
            >
              {label(code.split(".")[1])}
              <X />
            </Button>
          ))}
          {(query.result || query.reason?.length) && !data.data?.totalCount ? (
            <Button variant="link" disabled={dirty} onClick={() => apply()}>
              {t("qClear")}
            </Button>
          ) : null}
        </section>
      )}
    </>
  );
}
