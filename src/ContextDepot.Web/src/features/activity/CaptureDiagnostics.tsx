import { useExpiry } from "./use-capture-expiry";
import { Fragment, useState, useEffect, useCallback, useRef } from "react";
import { createPortal } from "react-dom";
import {
  CircleCheck,
  Clock3,
  CircleMinus,
  CircleAlert,
  CircleHelp,
  ChevronDown,
  ArrowLeft,
  ArrowUpRight,
} from "lucide-react";
import { Tabs, TabsList, TabsTrigger, TabsContent } from "@/components/ui/tabs";
import { Button } from "@/components/ui/button";
import { RadioGroup, RadioGroupItem } from "@/components/ui/radio-group";
import { Skeleton } from "@/components/ui/skeleton";
import {
  Collapsible,
  CollapsibleTrigger,
  CollapsibleContent,
} from "@/components/ui/collapsible";
import { useRequestResource } from "@/hooks/use-request-resource";
import { activityLocalDay } from "./activity-time";
import { captureEvidence, type Round } from "./capture-api";
import { useCaptureText } from "./use-capture-text";
import { CaptureReviewAction } from "./CaptureReviewAction";
import { CaptureBadge } from "./CaptureBadge";

type Timeline = NonNullable<Round["timeline"]>;
/** Live turn shared by the call drawer, turn drawer and inline session. */
type Props = {
  turn: Round;
  /** Fixed action area of the owning drawer. */
  footer: HTMLElement | null;
  /** Recheck the original entry point on expiry or loss of access. */
  onLost: () => void;
  inline?: boolean;
  standalone?: boolean;
  /** Restore only the tab after refresh. Candidate disclosures always start closed. */
  initialTab?: string;
  restoredIndex?: number;
  onTab?: (tab: string) => void;
};
const icons = new Map([
  ["done", CircleCheck],
  ["waiting", Clock3],
  ["skipped", CircleMinus],
  ["failed", CircleAlert],
]);
const clients = new Map([
  ["codex", "Codex"],
  ["thinkrail", "ThinkRail"],
  ["pi", "Pi"],
]);
const guidance = new Map([
  ["waitingUser", "checkStart"],
  ["waitingAssistant", "checkEnd"],
  ["noMatch", "checkSpace"],
  ["ambiguous", "checkSpace"],
  ["incomplete", "checkPair"],
  ["failed", "checkReceipt"],
]);

/** Show only observed steps. Scheduled retry times never occupy the event time column. */
function Steps({ turn, timeline }: { turn: Round; timeline: Timeline }) {
  const { t, label, time, language } = useCaptureText();
  const clock = new Intl.DateTimeFormat(language, {
    hour: "2-digit",
    minute: "2-digit",
    second: "2-digit",
    hourCycle: "h23",
  });
  const attempts = timeline.steps.filter((s) => s.attempts);
  const codes = [
    ...new Set(timeline.steps.flatMap((s) => (s.reason ? [s.reason] : []))),
  ];
  return (
    <>
      <ol className="diagnostic-steps" aria-label={t("timeline")}>
        {timeline.steps.map((step, i) => {
          const Icon = icons.get(step.state) ?? CircleHelp;
          const workspace =
            ["specified", "routing"].includes(step.stage) &&
            step.state === "done"
              ? turn.workspaceLabel
              : null;
          return (
            <li key={i} data-state={step.state}>
              <Icon aria-hidden="true" />
              <section>
                <h4>
                  {label("step_" + step.stage)}
                  <span className="sr-only">
                    {" "}
                    · {label("state_" + step.state)}
                  </span>
                </h4>
                {workspace && <p>{workspace}</p>}
                {step.reason && step.reason !== turn.result.status && (
                  <p>{label(step.reason)}</p>
                )}
                {step.stage === "completion" &&
                  turn.result.candidates.length > 0 && (
                    <p>
                      {t("committed", { count: turn.result.candidates.length })}
                    </p>
                  )}
                {step.retryAt && (
                  <p>
                    {t("next")} · {time(step.retryAt)}
                  </p>
                )}
              </section>
              {step.at ? (
                <time dateTime={step.at}>
                  {activityLocalDay(step.at) ===
                  activityLocalDay(turn.receivedAt)
                    ? clock.format(new Date(step.at))
                    : time(step.at)}
                </time>
              ) : (
                step.state !== "done" &&
                !step.stage.startsWith("waiting") && (
                  <small>{label("state_" + step.state)}</small>
                )
              )}
            </li>
          );
        })}
      </ol>
      {(timeline.extractor ||
        attempts.length > 0 ||
        turn.processingStage ||
        codes.length > 0) && (
        <Collapsible className="diagnostic-tech" asChild>
          <section>
            <CollapsibleTrigger className="group flex min-h-11 w-full items-center justify-between">
              {t("technical")}
              <ChevronDown
                aria-hidden="true"
                className="size-4 group-data-[state=open]:rotate-180"
              />
            </CollapsibleTrigger>
            <CollapsibleContent>
              <dl className="activity-detail-facts">
                {turn.processingStage && (
                  <>
                    <dt>{t("stage")}</dt>
                    <dd>{label(turn.processingStage)}</dd>
                  </>
                )}
                {codes.length > 0 && (
                  <>
                    <dt>{t("statusCode")}</dt>
                    <dd>{codes.join(" · ")}</dd>
                  </>
                )}
                {timeline.extractor && (
                  <>
                    <dt>{t("extractor")}</dt>
                    <dd>{timeline.extractor}</dd>
                  </>
                )}
                {attempts.map((s, i) => (
                  <Fragment key={i}>
                    <dt>{label("step_" + s.stage)}</dt>
                    <dd>{t("attempts", { count: s.attempts })}</dd>
                  </Fragment>
                ))}
              </dl>
            </CollapsibleContent>
          </section>
        </Collapsible>
      )}
    </>
  );
}

/** An open candidate owns its request and drops the response when unmounted. */
function Evidence({
  turn,
  index,
  footer,
  onLost,
}: {
  turn: Round;
  index: number;
  footer: HTMLElement | null;
  onLost: () => void;
}) {
  const { t } = useCaptureText();
  const [attempt, retry] = useState(0);
  const [target, setTarget] = useState<string>();
  const load = useCallback(
    (signal: AbortSignal) =>
      captureEvidence(
        target ? { targetRef: target } : { turnRef: turn.turnRef, index },
        signal,
      ),
    [target, turn.turnRef, index],
  );
  const { data, error, pending } = useRequestResource(
    target ? "related" : "candidate",
    attempt,
    load,
  );
  const expired = useExpiry(data?.deadline, onLost);
  const denied = error?.kind === "notFound" || error?.kind === "forbidden";
  useEffect(() => {
    if (denied) onLost();
  }, [denied, onLost]);
  const [choice, choose] = useState(0);
  if (expired || denied) return null;
  const reason = turn.result.candidates[index]?.reason;
  const advice =
    reason === "conflict" && data?.targets.length
      ? "checkConflict"
      : reason === "insufficient_support" || reason === "semantic_mismatch"
        ? "checkSupport"
        : "checkEvidence";
  return (
    <section
      className="candidate-evidence"
      aria-live="polite"
      aria-busy={pending}
    >
      {pending ? (
        <Skeleton className="h-16" aria-label={t("loadingEvidence")} />
      ) : error ? (
        <p>{t("evidenceError")}</p>
      ) : !data?.summary ? (
        <>
          <p>{t("noEvidence")}</p>
          <small>{t(advice)}</small>
        </>
      ) : (
        <>
          <h5>{target ? t("currentKnowledge") : t("summary")}</h5>
          <p>{data.summary}</p>
          {data.quote && (
            <>
              <h5>{t("quote")}</h5>
              <blockquote>{data.quote}</blockquote>
            </>
          )}
          {data.conflicts.length > 0 && (
            <p>
              {t("turnConflict")} ·{" "}
              {data.conflicts
                .map((i) => t("candidate", { number: i + 1 }))
                .join(" · ")}
            </p>
          )}
          {data.targets.length > 1 ? (
            <RadioGroup
              aria-label={t("original")}
              value={String(choice)}
              onValueChange={(value) => choose(Number(value))}
            >
              {data.targets.map((item, i) => (
                <label className="flex items-start gap-2 py-2" key={i}>
                  <RadioGroupItem className="mt-1" value={String(i)} />
                  <span>
                    {t("original")} {i + 1} ·{" "}
                    {item.updated ? t("changed") : item.summary}
                  </span>
                </label>
              ))}
            </RadioGroup>
          ) : (
            data.targets[0] && (
              <>
                <h5>{t("original")}</h5>
                <p>
                  {data.targets[0].updated
                    ? t("changed")
                    : data.targets[0].summary}
                </p>
              </>
            )
          )}
          {!target && data.review && footer && (
            <CaptureReviewAction
              key={data.deadline}
              index={index}
              deadline={data.deadline}
              initial={data.review}
              footer={footer}
              turnRef={turn.turnRef}
              onLost={onLost}
            />
          )}
          {!target && !data.review && reason && !data.conflicts.length && (
            <small>{t(advice)}</small>
          )}
        </>
      )}
      {footer &&
        createPortal(
          <>
            {error?.retryable && (
              <Button variant="outline" onClick={() => retry((a) => a + 1)}>
                {t("retryEvidence")}
              </Button>
            )}
            {target ? (
              <Button
                variant="outline"
                onClick={() => {
                  choose(0);
                  setTarget(undefined);
                }}
              >
                <ArrowLeft />
                {t("backCandidate")}
              </Button>
            ) : (
              data?.targets[choice] && (
                <Button
                  variant="outline"
                  onClick={() => setTarget(data.targets[choice].targetRef)}
                >
                  <ArrowUpRight />
                  {t("openKnowledge")}
                </Button>
              )
            )}
          </>,
          footer,
        )}
    </section>
  );
}

/** At most one evidence request is active in the drawer. */
function Candidates({ turn, footer, onLost, restoredIndex }: Props) {
  const { t, label } = useCaptureText();
  const [selected, select] = useState<number>();
  return (
    <ol className="diagnostic-candidates divide-y">
      {turn.result.candidates.map((c) => (
        <li key={c.index}>
          <Collapsible
            open={selected === c.index}
            onOpenChange={(open) => select(open ? c.index : undefined)}
          >
            <CollapsibleTrigger
              autoFocus={
                (restoredIndex ?? turn.matchedCandidateIndices?.[0]) === c.index
              }
              className="group flex w-full flex-wrap items-center gap-2 py-4 text-left text-sm"
            >
              <strong>{t("candidate", { number: c.index + 1 })}</strong>
              <CaptureBadge status={c.outcome} />
              {turn.matchedCandidateIndices?.includes(c.index) && (
                <small className="text-primary">{t("qMatch")}</small>
              )}
              {c.reason && (
                <span className="text-muted-foreground">{label(c.reason)}</span>
              )}
              <ChevronDown
                aria-hidden="true"
                className="ms-auto size-4 group-data-[state=open]:rotate-180"
              />
            </CollapsibleTrigger>
            {selected === c.index && (
              <CollapsibleContent>
                <Evidence
                  turn={turn}
                  index={c.index}
                  footer={footer}
                  onLost={onLost}
                />
              </CollapsibleContent>
            )}
          </Collapsible>
        </li>
      ))}
    </ol>
  );
}

/** Share live diagnostics across call, turn and inline session views. */
export function CaptureDiagnostics(props: Props) {
  const { turn, inline, standalone, onLost } = props;
  const { result, timeline } = turn;
  const { t, label, time } = useCaptureText();
  const [tab, setTab] = useState(
    result.candidates.length
      ? (props.initialTab ??
          (props.turn.matchedCandidateIndices?.length
            ? "candidates"
            : "timeline"))
      : "timeline",
  );
  const lost = useRef(false);
  const invalidate = useCallback(() => {
    if (lost.current) return;
    lost.current = true;
    onLost();
  }, [onLost]);
  const expired = useExpiry(timeline?.deadline, invalidate);
  if (!timeline || expired) return null;
  const count = result.candidates.length;
  const excluded = result.candidates.filter((c) =>
    ["skipped", "rejected"].includes(c.outcome),
  ).length;
  const counts = [
    result.createdCount && t("added", { count: result.createdCount }),
    result.reusedCount && t("reusedCount", { count: result.reusedCount }),
    excluded && t("excluded", { count: excluded }),
  ].filter(Boolean);
  const hint = guidance.get(result.status);
  const title =
    result.status === "noneAccepted"
      ? t("noAddition")
      : result.status === "retry" && turn.processingStage
        ? t("retryStage", { stage: label(turn.processingStage) })
        : counts.join(" · ") || label(result.status);
  return (
    <section className="capture-diagnostics">
      {standalone && (
        <p className="text-sm text-muted-foreground">
          {turn.workspaceLabel ?? t("unbound")} ·{" "}
          {clients.get(timeline.source) ?? t("unknown")} ·{" "}
          {time(turn.receivedAt)}
        </p>
      )}
      {!inline && (
        <header>
          <strong>{title}</strong>
          {count > 0 && (
            <CaptureBadge status="created">{t("state_done")}</CaptureBadge>
          )}
        </header>
      )}
      {result.status === "noneAccepted" ? (
        <p>{t("notAccepted", { count })}</p>
      ) : (
        hint && <p>{label(hint)}</p>
      )}
      {count ? (
        <Tabs
          value={tab}
          onValueChange={(value) => {
            setTab(value);
            props.onTab?.(value);
          }}
        >
          <TabsList className="border-b">
            <TabsTrigger value="timeline">{t("timeline")}</TabsTrigger>
            <TabsTrigger value="candidates">
              {t("knowledge")}{" "}
              <span className="ms-1 text-xs tabular-nums">{count}</span>
            </TabsTrigger>
          </TabsList>
          <TabsContent key={tab} value={tab}>
            {tab === "timeline" ? (
              <Steps turn={turn} timeline={timeline} />
            ) : (
              <Candidates {...props} onLost={invalidate} />
            )}
          </TabsContent>
        </Tabs>
      ) : (
        <>
          <h3 className="border-b py-3 font-medium">{t("timeline")}</h3>
          <Steps turn={turn} timeline={timeline} />
        </>
      )}
    </section>
  );
}
