import { useEffect, useRef, useState } from "react";
import { reviewRequestId } from "../reviews/api";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { AppSelect } from "@/components/ui/AppSelect";
import { ActivityDetailBody, ActivityDetailSheet } from "./ActivityDetailSheet";
import { activityLocalDay, activityDayLabel } from "./activity-time";
import { recoverWorkspace, type Round } from "./capture-api";
import { useCaptureText } from "./use-capture-text";

type Choice = NonNullable<Awaited<ReturnType<typeof recoverWorkspace>>>;

/** A page-local selection. Each chosen turn has its own authorization and receipt. */
export function WorkspaceRecovery({
  rounds,
  invalidate,
}: {
  rounds: Round[];
  invalidate: () => void;
}) {
  const { t, time } = useCaptureText();
  const [open, show] = useState(false);
  return (
    <>
      <Button
        variant="outline"
        size="sm"
        className="my-2 min-h-11"
        onClick={() => show(true)}
      >
        {t("assignSpace")} · {rounds.length}
      </Button>
      {open && (
        <ActivityDetailSheet
          heading={t("assignSpace")}
          onClose={() => show(false)}
        >
          <RecoveryForm
            key={rounds.map((round) => round.turnRef).join(":")}
            rounds={rounds}
            time={time}
            done={() => {
              show(false);
              invalidate();
            }}
          />
        </ActivityDetailSheet>
      )}
    </>
  );
}

/** Discard inspection tickets on any selection change, expiry or navigation. */
function RecoveryForm({
  rounds,
  time,
  done,
}: {
  rounds: Round[];
  time: (s: string) => string;
  done: () => void;
}) {
  const { t, label, language } = useCaptureText();
  const [selected, setSelected] = useState(rounds.length === 1 ? rounds : []);
  const [tickets, setTickets] = useState<Choice[]>([]);
  const [target, setTarget] = useState("");
  const [busy, setBusy] = useState(false);
  const [failed, setFailed] = useState(false);
  const [ignore, setIgnore] = useState(false);
  const active = useRef<AbortController | null>(null);
  useEffect(() => () => active.current?.abort(), []);
  const [page] = useState(rounds);
  const [previews, setPreviews] = useState<Record<string, Choice | null>>({});
  useEffect(() => {
    const controller = new AbortController();
    // Bound concurrent inspections and keep private hints scoped to this open page.
    async function inspectPage() {
      for (const round of page) {
        if (controller.signal.aborted) return;
        const value = await recoverWorkspace(
          round.turnRef,
          controller.signal,
        ).catch(() => null);
        if (controller.signal.aborted) return;
        setPreviews((previous) => ({ ...previous, [round.turnRef]: value }));
      }
    }
    void inspectPage();
    return () => controller.abort();
  }, [page]);
  const deadline = Math.min(
    ...Object.values(previews).map((item) => item?.deadline ?? Infinity),
  );
  const available = rounds.filter((round) => previews[round.turnRef]);
  const loading = Object.keys(previews).length < page.length;
  function clearSelection() {
    setPreviews((previous) =>
      Object.fromEntries(Object.keys(previous).map((key) => [key, null])),
    );
    setTickets([]);
    setTarget("");
    setSelected([]);
    setIgnore(false);
    setFailed(true);
  }
  useEffect(() => {
    if (!Number.isFinite(deadline)) return;
    const timer = setTimeout(
      clearSelection,
      Math.max(0, deadline - Date.now()),
    );
    return () => clearTimeout(timer);
  }, [deadline]);
  const choices =
    tickets[0]?.choices.filter((item) =>
      tickets.every((ticket) =>
        ticket.choices.some(
          (c) => c.value === item.value && c.label === item.label,
        ),
      ),
    ) ?? [];
  async function run(action: "inspect" | "retry" | "ignore" | "assign") {
    if (busy || !selected.length) return;
    if (action === "inspect") {
      const inspected = selected.map((round) => previews[round.turnRef]);
      if (
        Date.now() >= deadline ||
        !inspected.every((ticket): ticket is Choice => !!ticket)
      ) {
        clearSelection();
        return;
      }
      setTickets(inspected);
      return;
    }
    if (tickets.length !== selected.length || Date.now() >= deadline) {
      clearSelection();
      return;
    }
    const controller = new AbortController();
    active.current = controller;
    setBusy(true);
    setFailed(false);

    const failures: string[] = [];
    for (const [index, round] of selected.entries()) {
      if (controller.signal.aborted) return;
      if (Date.now() >= deadline) {
        failures.push(time(round.receivedAt));
        continue;
      }
      try {
        await recoverWorkspace(round.turnRef, controller.signal, {
          action,
          requestId: reviewRequestId(),
          confirmation: tickets[index].confirmation,
          workspaceId: action === "assign" ? target : undefined,
        });
      } catch {
        failures.push(time(round.receivedAt));
      }
    }
    if (controller.signal.aborted) return;
    setBusy(false);
    const message = t("recoveryResult", {
      n: selected.length - failures.length,
      failed: failures.length,
    });
    if (failures.length)
      toast.error(message, { description: failures.join(", ") });
    else toast.success(message);
    done();
  }
  const checked = (round: Round) =>
    selected.some((item) => item.turnRef === round.turnRef);
  function select(next: Round[]) {
    setSelected(next);
    setTickets([]);
    setTarget("");
    setFailed(false);
    setIgnore(false);
  }
  const inspected = tickets.length > 0;
  const stage = ignore ? "clear" : inspected ? "inspect" : "select";
  const previousStage = useRef(stage);
  const content = useRef<HTMLElement>(null);
  useEffect(() => {
    if (previousStage.current === stage) return;
    previousStage.current = stage;
    content.current?.focus({ preventScroll: true });
  }, [stage]);
  const visible = inspected ? selected : rounds;
  const clock = new Intl.DateTimeFormat(language, {
    timeStyle: "medium",
    hourCycle: "h23",
  });
  const count = t("selectedTurns", {
    n: selected.length,
    total: rounds.length,
  });
  const actions = (
    <>
      {!inspected ? (
        <Button
          disabled={
            busy ||
            !selected.length ||
            selected.some((r) => !previews[r.turnRef])
          }
          onClick={() => void run("inspect")}
        >
          {busy ? t("checkingTargets") : t("checkTargets")}
        </Button>
      ) : ignore ? (
        <>
          <Button
            variant="outline"
            disabled={busy}
            onClick={() => setIgnore(false)}
          >
            {t("cancelClear")}
          </Button>
          <Button
            variant="destructive"
            disabled={busy}
            onClick={() => void run("ignore")}
          >
            {t("clearSelected", { n: selected.length })}
          </Button>
        </>
      ) : (
        <>
          <Button
            variant="outline"
            disabled={busy}
            onClick={() => select(selected)}
          >
            {t("editSelection")}
          </Button>
          <Button disabled={!target || busy} onClick={() => void run("assign")}>
            {t("confirmTarget")}
          </Button>
        </>
      )}
    </>
  );
  return (
    <ActivityDetailBody key={stage} label={t("assignSpace")} actions={actions}>
      <section
        ref={content}
        tabIndex={-1}
        aria-label={
          ignore
            ? t("clearTarget")
            : inspected
              ? t("chooseSpace")
              : t("chooseTurns")
        }
        className="grid min-w-0 gap-4 outline-none"
      >
        {failed && (
          <p role="alert" className="text-destructive">
            {t("recoveryError")}
          </p>
        )}
        {busy && <p role="status">{t("checkingTargets")}</p>}
        {!inspected ? (
          <p className="text-muted-foreground">{t("chooseTurns")}</p>
        ) : ignore ? (
          <p role="alert" className="font-medium text-destructive">
            {t("recoveryWarning")}
          </p>
        ) : (
          <section className="grid min-w-0 gap-2">
            <h3 className="font-medium">{t("space")}</h3>
            {choices.length ? (
              <AppSelect
                label={t("space")}
                className="min-h-11 w-full min-w-0"
                placeholder={t("chooseSpace")}
                options={choices}
                value={target}
                disabled={busy}
                onChange={setTarget}
              />
            ) : (
              <p>{t("noTargets")}</p>
            )}
            {target && (
              <p className="break-all">
                {choices.find((c) => c.value === target)?.label}
              </p>
            )}
            <p className="text-xs text-muted-foreground">
              {t("confirmBy")}{" "}
              {time(
                tickets.reduce((a, b) =>
                  Date.parse(a.ticketUntil) < Date.parse(b.ticketUntil) ? a : b,
                ).ticketUntil,
              )}
            </p>
            <p className="text-xs text-muted-foreground">
              {t("recoveryUntil")}{" "}
              {time(
                tickets.reduce((a, b) =>
                  Date.parse(a.until) < Date.parse(b.until) ? a : b,
                ).until,
              )}
            </p>
          </section>
        )}
        <section className="min-w-0">
          <header className="flex min-h-11 flex-wrap items-center justify-between gap-2 border-b">
            {!inspected ? (
              <label className="flex min-h-11 cursor-pointer items-center gap-3 font-medium">
                <Checkbox
                  checked={
                    (available.length > 0 &&
                      selected.length === available.length) ||
                    (selected.length ? "indeterminate" : false)
                  }
                  disabled={busy || loading || !available.length}
                  onCheckedChange={(value) => select(value ? available : [])}
                />
                {t("selectAllTurns")}
              </label>
            ) : (
              <h3 className="font-medium">{t("selectedList")}</h3>
            )}
            <span role="status" className="text-muted-foreground">
              {count}
            </span>
          </header>
          {visible.map((round, index) => {
            const day = activityLocalDay(round.receivedAt);
            const ticket = previews[round.turnRef];
            const suggested = ticket?.choices.find(
              (c) => c.value === ticket.suggestedWorkspaceId,
            );
            const hint = !ticket
              ? null
              : suggested
                ? t("projectHintMatch", { path: suggested.label })
                : ticket.ambiguous
                  ? label("ambiguous")
                  : ticket.choices.length === 1
                    ? t("onlyChoice", { path: ticket.choices[0].label })
                    : ticket.choices.length
                      ? t("manualChoice")
                      : t("noTargets");
            const stamp = (
              <time dateTime={round.receivedAt} title={time(round.receivedAt)}>
                {clock.format(new Date(round.receivedAt))}
              </time>
            );
            return (
              <section key={round.turnRef}>
                {(index === 0 ||
                  day !== activityLocalDay(visible[index - 1].receivedAt)) && (
                  <h4 className="pt-4 pb-1 text-xs font-medium text-muted-foreground">
                    {activityDayLabel(day, language).full}
                  </h4>
                )}
                <label className="recovery-row">
                  {!inspected && (
                    <Checkbox
                      checked={checked(round)}
                      disabled={busy || !ticket}
                      onCheckedChange={(value) =>
                        select(
                          rounds.filter((r) =>
                            r.turnRef === round.turnRef ? !!value : checked(r),
                          ),
                        )
                      }
                    />
                  )}
                  <span className="grid min-w-0 flex-1 gap-1">
                    <span className="text-xs text-muted-foreground">
                      {stamp}
                    </span>
                    <span className="font-medium">
                      {ticket === undefined
                        ? t("loadingTopic")
                        : ticket === null
                          ? t("recoveryError")
                          : ticket.topic || t("hiddenTopic")}
                    </span>
                    {hint && (
                      <span
                        className={
                          suggested
                            ? "text-xs text-primary"
                            : "text-xs text-muted-foreground"
                        }
                      >
                        {hint}
                      </span>
                    )}
                    {inspected && ticket && (
                      <span className="text-xs text-muted-foreground">
                        {label(
                          ticket.ambiguous
                            ? "ambiguous"
                            : (ticket.reason ?? "noMatch"),
                        )}
                      </span>
                    )}
                  </span>
                </label>
              </section>
            );
          })}
        </section>
        {inspected && !ignore && (
          <section className="flex flex-wrap items-center justify-between gap-2">
            {tickets.every((ticket) => ticket.canRetry) && (
              <Button
                className="min-h-11"
                variant="outline"
                disabled={busy}
                onClick={() => void run("retry")}
              >
                {t("retryTarget")}
              </Button>
            )}
            <Button
              className="min-h-11 text-destructive"
              variant="ghost"
              disabled={busy}
              onClick={() => setIgnore(true)}
            >
              {t("clearTarget")}
            </Button>
          </section>
        )}
      </section>
    </ActivityDetailBody>
  );
}
