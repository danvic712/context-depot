import { useCallback, useState, useEffect, type ReactNode } from "react";
import { useLocation, useNavigate } from "react-router";
import {
  CircleCheck,
  ArrowLeft,
  ArrowRight,
  RefreshCw,
  ChevronRight,
  Info,
} from "lucide-react";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import {
  Collapsible,
  CollapsibleContent,
  CollapsibleTrigger,
} from "@/components/ui/collapsible";
import {
  activityReturn,
  ReviewNotice,
  ReviewOrigin,
  type RoundPosition,
} from "./capture-return";
import { CaptureDiagnostics } from "./CaptureDiagnostics";
import { WorkspaceRecovery } from "./WorkspaceRecovery";
import { CaptureBadge } from "./CaptureBadge";
import {
  CaptureResultSkeleton,
  CaptureRoundsSkeleton,
} from "./activity-skeletons";
import { Badge } from "@/components/ui/badge";
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import { ActivityDetailBody } from "./ActivityDetailSheet";
import { ActivityListPagination } from "./ActivityListPagination";
import { useRequestResource } from "@/hooks/use-request-resource";
import {
  captureDetail,
  captureTurns,
  type Round,
  type SessionRow,
} from "./capture-api";
import type { ActivitySpanIdentity } from "./activity-identity";

import { useCaptureText } from "./use-capture-text";
const guidance: Record<string, string> = {
  waitingUser: "checkStart",
  waitingAssistant: "checkEnd",
  incomplete: "checkPair",
  routing: "checkLater",
  handoff: "checkLater",
  retry: "checkLater",
  processing: "checkLater",
  queued: "checkLater",
  noMatch: "checkSpace",
  ambiguous: "checkSpace",
  failed: "checkReceipt",
  unknown: "checkReceipt",
  created: "countPolicy",
};

type Conclusion = Round["result"];

/** A reason common to every candidate only needs to appear in the summary. */
function sharedReason(result: Conclusion) {
  return result.candidates.every(
    (candidate) => candidate.reason === result.reason,
  );
}

/** Mixed outcomes keep their individual reasons beside the relevant candidates. */
function Decision({
  result,
  expanded = true,
}: {
  result: Conclusion;
  expanded?: boolean;
}) {
  const { t, label } = useCaptureText();
  const created = result.createdCount
    ? t("added", { count: result.createdCount })
    : undefined;
  const reused = result.reusedCount
    ? t("reusedCount", { count: result.reusedCount })
    : undefined;
  const excludedCount = result.candidates.filter(
    (c) => c.outcome === "skipped" || c.outcome === "rejected",
  ).length;
  const excluded = excludedCount
    ? t("excluded", { count: excludedCount })
    : undefined;
  const listedBelow =
    expanded &&
    !sharedReason(result) &&
    result.candidates.some((candidate) => candidate.reason === result.reason);
  const reason = result.reason && !listedBelow && label(result.reason);
  const count =
    result.status === "created"
      ? created
      : result.status === "reuseOnly"
        ? reused
        : result.status === "noneAccepted"
          ? excluded
          : undefined;
  return (
    <span className="capture-decision">
      <CaptureBadge status={result.status}>{count}</CaptureBadge>
      {created && result.status !== "created" && <span>{created}</span>}
      {reused && result.status !== "reuseOnly" && <span>{reused}</span>}
      {excluded && result.status !== "noneAccepted" && <span>{excluded}</span>}
      {reason && reason !== label(result.status) && <strong>{reason}</strong>}
    </span>
  );
}

/** Inline rounds already name their workspace and receipt time in the trigger. */
function ProcessingDetails({
  result,
  turn,
  inline = false,
}: {
  result: Conclusion;
  turn?: Round;
  inline?: boolean;
}) {
  const { t, label, time } = useCaptureText();
  const hint = guidance[result.status];
  const showCandidateReasons = !sharedReason(result);
  return (
    <section className="capture-detail">
      {hint && <p>{label(hint)}</p>}
      {result.candidates.some((c) => c.outcome === "skipped") && (
        <p>{t("unchanged")}</p>
      )}
      <dl className="activity-detail-facts">
        {turn && (
          <>
            {!inline && (
              <>
                <dt>{t("space")}</dt>
                <dd>{turn.workspaceLabel ?? t("unbound")}</dd>
                <dt>{t("received")}</dt>
                <dd>
                  <time dateTime={turn.receivedAt}>
                    {time(turn.receivedAt)}
                  </time>
                </dd>
              </>
            )}
            {turn.phases.length > 0 && (
              <>
                <dt>{t("phases")}</dt>
                <dd>{turn.phases.map(label).join(" · ")}</dd>
              </>
            )}
            {turn.workspaceSource && (
              <>
                <dt>{t("assignmentSource")}</dt>
                <dd>{label("assigned_" + turn.workspaceSource)}</dd>
              </>
            )}
            {turn.routingState &&
              label("route_" + turn.routingState) !== label(result.status) && (
                <>
                  <dt>{t("route")}</dt>
                  <dd>{label("route_" + turn.routingState)}</dd>
                </>
              )}
            {turn.processingStage && (
              <>
                <dt>{t("stage")}</dt>
                <dd>{label(turn.processingStage)}</dd>
              </>
            )}
            {turn.nextAttemptAt && (
              <>
                <dt>{t("next")}</dt>
                <dd>{time(turn.nextAttemptAt)}</dd>
              </>
            )}
          </>
        )}
        {result.completedAt && (
          <>
            <dt>{t("completed")}</dt>
            <dd>{time(result.completedAt)}</dd>
          </>
        )}
      </dl>
      {result.candidates.length > 0 && (
        <section className="activity-detail-facts capture-candidates">
          <h4>{t("candidates")}</h4>
          <ol className="divide-y">
            {result.candidates.map((c) => (
              <li key={c.index} className="flex flex-wrap items-center gap-2">
                {t("candidate", { number: c.index + 1 })}
                <Badge variant="outline">{label(c.outcome)}</Badge>
                {c.reason && showCandidateReasons && label(c.reason)}
              </li>
            ))}
          </ol>
        </section>
      )}
    </section>
  );
}

/** Fetch only expanded sessions, resolving the correct page when entered from a call. */
export function CaptureRounds({
  sessionRef,
  focus,
  initialPosition,
  onOpen,
  onSummary,
  footer = null,
  invalidate,
}: {
  sessionRef: string;
  focus?: string;
  initialPosition?: RoundPosition;
  invalidate: () => void;
  footer?: HTMLElement | null;
  onSummary?: (summary: SessionRow) => void;
  onOpen?: (ref: string, position: RoundPosition) => void;
}) {
  const { t, time, label } = useCaptureText();
  const location = useLocation();
  const [paging, setPaging] = useState({
    page: initialPosition?.page ?? 1,
    size: initialPosition?.size ?? 12,
    focus,
  });
  const [attempt, retry] = useState(0);
  const [selected, select] = useState<string | null>();
  const load = useCallback(
    (signal: AbortSignal) =>
      captureTurns(sessionRef, paging.focus, paging.page, paging.size, signal),
    [sessionRef, paging],
  );
  const { data, error, pending } = useRequestResource(
    JSON.stringify([sessionRef, paging, attempt]),
    attempt,
    load,
  );
  const page = data?.data;
  const lastPage = page
    ? Math.max(1, Math.ceil(page.totalCount / page.pageSize))
    : 1;
  useEffect(() => {
    if (
      error?.kind === "notFound" ||
      error?.kind === "forbidden" ||
      data?.enabled === false
    )
      invalidate();
    else if (data?.session) onSummary?.(data.session);
  }, [error, data, invalidate, onSummary]);
  if (error)
    return (
      <RequestFeedback
        compact
        title={t("error")}
        failure={error}
        onRetry={() => retry((a) => a + 1)}
      />
    );
  // Expiration or a grant change can remove the requested page between reads.
  if (page && paging.page > lastPage) {
    select(undefined);
    setPaging({ page: lastPage, size: paging.size, focus: undefined });
  }
  if (!data || paging.page > lastPage)
    return (
      <CaptureRoundsSkeleton label={t("loadingTurns")} inSheet={!onOpen} />
    );
  if (!page) return <p>{t("disabled")}</p>;
  return (
    <section className="capture-rounds" data-inline={!onOpen}>
      {!onOpen && <p className="capture-retention">{t("visibleTurns")}</p>}
      {onOpen &&
        page.items.some((r) => r.result.status === "awaitingWorkspace") && (
          <WorkspaceRecovery
            key={page.items[0].turnRef}
            rounds={page.items.filter(
              (r) => r.result.status === "awaitingWorkspace",
            )}
            invalidate={invalidate}
          />
        )}
      <ol className="capture-round-list" role="list">
        {page.items.map((round, index) => {
          const current =
            selected !== undefined
              ? selected === round.turnRef
              : index === data.focusIndex;
          const reasons = round.matchedReasons;
          const first = reasons[0]?.split(".")[1];
          const trigger = (
            <button
              type="button"
              ref={(element) => {
                if (element && !selected && current && !initialPosition)
                  element.focus();
              }}
              aria-haspopup={onOpen ? "dialog" : undefined}
              className="capture-round"
              data-matched={round.matched}
              onClick={
                onOpen
                  ? () =>
                      onOpen(round.turnRef, {
                        page: page.page,
                        size: page.pageSize,
                      })
                  : undefined
              }
            >
              <span className="capture-context">
                <time
                  dateTime={round.receivedAt}
                  className="text-muted-foreground"
                >
                  <span className="sr-only">{t("received")} </span>
                  {time(round.receivedAt)}
                </time>
                <span className="capture-workspace">
                  <span className="sr-only">{t("space")} </span>
                  {round.workspaceLabel ?? t("unbound")}
                  {round.matched && (
                    <span className="ms-2 text-xs text-primary">
                      <CircleCheck
                        aria-hidden="true"
                        className="inline size-3.5"
                      />{" "}
                      {t("qMatch")}
                      {first && " · " + label(first)}
                      {reasons.length > 1 &&
                        " · " + t("qReasonCount", { n: reasons.length })}
                    </span>
                  )}
                </span>
              </span>

              <Decision
                result={
                  (first && first === round.result.reason) ||
                  (current &&
                    !onOpen &&
                    round.timeline &&
                    round.result.candidates.length)
                    ? { ...round.result, reason: undefined }
                    : round.result
                }
                expanded={current && !onOpen}
              />
              <ChevronRight className="ms-auto size-4" aria-hidden="true" />
            </button>
          );
          return onOpen ? (
            <li key={round.turnRef}>{trigger}</li>
          ) : (
            <Collapsible
              asChild
              key={round.turnRef}
              open={current}
              onOpenChange={(open) => select(open ? round.turnRef : null)}
            >
              <li>
                <CollapsibleTrigger asChild>{trigger}</CollapsibleTrigger>
                <CollapsibleContent
                  className="activity-disclosure"
                  inert={!current}
                >
                  {current &&
                    (round.timeline ? (
                      <ReviewOrigin
                        value={{ page: page.page, size: page.pageSize }}
                      >
                        <CaptureDiagnostics
                          turn={round}
                          restoredIndex={
                            selected === undefined
                              ? activityReturn(location.key)?.index
                              : undefined
                          }
                          inline
                          initialTab={
                            selected === undefined &&
                            activityReturn(location.key)
                              ? "candidates"
                              : undefined
                          }
                          footer={footer}
                          onLost={() => {
                            select(undefined);
                            retry((n) => n + 1);
                          }}
                        />
                      </ReviewOrigin>
                    ) : (
                      <ProcessingDetails
                        result={round.result}
                        turn={round}
                        inline
                      />
                    ))}
                </CollapsibleContent>
              </li>
            </Collapsible>
          );
        })}
      </ol>
      {page.totalCount > page.pageSize && (
        <ActivityListPagination
          page={page.page}
          pageSize={page.pageSize}
          totalCount={page.totalCount}
          itemCount={page.items.length}
          loading={pending}
          errorTitle={t("error")}
          onRetry={() => retry((a) => a + 1)}
          onPageChange={(page) => {
            select(undefined);
            setPaging({ ...paging, page, focus: undefined });
          }}
          onPageSizeChange={(size) => {
            select(undefined);
            setPaging({ page: 1, size, focus: undefined });
          }}
        />
      )}
    </section>
  );
}

interface CaptureDetailProps {
  children?: ReactNode;
  onRelated?: () => void;
  invalidate?: () => void;
  target: ActivitySpanIdentity | string;
}

/** Discard cached results on every transition, including browser Back and Forward. */
export function CaptureDetail(props: CaptureDetailProps) {
  const location = useLocation();
  const [notice, setNotice] = useState<"qLost" | "qBasisChanged">();
  const [sessionLost, setSessionLost] = useState(false);
  const session =
    typeof props.target !== "string" && location.state?.captureDrill === true;
  return (
    <ReviewNotice value={setNotice}>
      <CaptureView
        notice={notice}
        key={session ? "session" : "detail"}
        {...props}
        session={session}
        sessionLost={sessionLost}
        setSessionLost={setSessionLost}
      />
    </ReviewNotice>
  );
}

function CaptureView({
  notice,
  children,
  onRelated,
  target,
  invalidate,
  session,
  sessionLost,
  setSessionLost,
}: CaptureDetailProps & {
  notice?: "qLost" | "qBasisChanged";
  session: boolean;
  sessionLost: boolean;
  setSessionLost: (lost: boolean) => void;
}) {
  const { t, label } = useCaptureText();
  const navigate = useNavigate(),
    location = useLocation();
  const [restored] = useState(() => activityReturn(location.key));
  const [attempt, refresh] = useState(0);
  const key =
    typeof target === "string" ? target : target.traceId + "/" + target.spanId;
  const load = useCallback(
    (signal: AbortSignal) => captureDetail(target, signal),
    [target],
  );
  const { data, error, pending } = useRequestResource(
    key + ":" + attempt,
    attempt,
    load,
  );
  const returnToCall = useCallback(() => {
    void navigate(-1);
  }, [navigate]);
  const sessionUnavailable = useCallback(() => {
    setSessionLost(true);
    returnToCall();
  }, [setSessionLost, returnToCall]);
  useEffect(() => {
    const denied = error?.kind === "notFound" || error?.kind === "forbidden";
    if (session && (denied || (data && !data.sessionRef))) {
      sessionUnavailable();
    } else if (
      denied ||
      data?.state === "disabled" ||
      data?.state === "unavailable"
    ) {
      invalidate?.();
    }
  }, [data, error, invalidate, session, sessionUnavailable]);
  const standalone = typeof target === "string";
  const [diagnosticTab, setDiagnosticTab] = useState<{
    key: string;
    tab: string;
  }>();
  const [footer, setFooter] = useState<HTMLSpanElement | null>(null);
  const recheck = useCallback(() => {
    refresh((a) => a + 1);
  }, []);
  const historical = data?.state === "final" && !data.turn;
  const showSession =
    !session && !standalone && !!data?.sessionRef && !!data.result;
  const loadingCallResult =
    !standalone && !session && pending && !data && !error;
  const iconOnly = session || showSession || loadingCallResult || !!onRelated;
  const actions = (
    <>
      {(!session || error?.retryable) && (
        <Button
          variant="outline"
          size={iconOnly ? "icon" : "default"}
          aria-label={t("refresh")}
          title={t("refresh")}
          disabled={pending}
          aria-busy={pending}
          onClick={() => {
            setSessionLost(false);
            refresh((a) => a + 1);
          }}
        >
          <RefreshCw
            aria-hidden="true"
            className={pending ? "motion-safe:animate-spin" : undefined}
          />
          {!iconOnly && t("refresh")}
        </Button>
      )}

      {session && (
        <Button variant="outline" onClick={returnToCall}>
          <ArrowLeft aria-hidden="true" />
          {t("back")}
        </Button>
      )}
      {loadingCallResult && (
        <Skeleton aria-hidden="true" className="h-11 w-34 max-w-full" />
      )}
      {showSession && (
        <Button
          variant="outline"
          onClick={() => {
            setSessionLost(false);
            void navigate(location.pathname, {
              state: { ...location.state, captureDrill: true },
              preventScrollReset: true,
            });
          }}
        >
          <ArrowRight aria-hidden="true" /> {t("show")}
        </Button>
      )}
      {onRelated && (
        <Button variant="outline" onClick={onRelated} title={t("hint")}>
          <ArrowRight aria-hidden="true" /> {t("related")}
        </Button>
      )}
      <span className="contents" ref={setFooter} />
    </>
  );
  return (
    <ActivityDetailBody
      label={standalone ? t("sessions") : t("title")}
      actions={actions}
    >
      {children}
      {notice && (
        <p className="text-sm text-muted-foreground" role="status">
          {t(notice)}
        </p>
      )}
      <section className="capture-view" aria-busy={pending}>
        {(!data?.turn?.timeline || session) &&
          (!standalone || data || error) && (
            <header className="capture-view-heading">
              {standalone && data?.result ? (
                <Decision result={data.result} />
              ) : (
                <h3>
                  {session ? t("sessions") : t("title")}
                  {historical && (
                    <Badge variant="outline">{t("history")}</Badge>
                  )}
                </h3>
              )}
            </header>
          )}
        {!session && sessionLost && (
          <p role="status" className="text-xs text-muted-foreground">
            {t("sessionLost")}
          </p>
        )}
        {error ? (
          <RequestFeedback
            compact
            title={t("error")}
            failure={error}
            pending={pending}
          />
        ) : !data ? (
          session ? (
            <CaptureRoundsSkeleton label={t("loadingTurns")} inSheet />
          ) : (
            <CaptureResultSkeleton label={t("loadingResult")} />
          )
        ) : session && data.sessionRef ? (
          <CaptureRounds
            sessionRef={data.sessionRef}
            footer={footer}
            focus={restored?.turn ?? data.turnRef}
            initialPosition={restored?.position}
            invalidate={sessionUnavailable}
          />
        ) : data.turn?.timeline ? (
          <CaptureDiagnostics
            key={data.turn.turnRef}
            turn={data.turn}
            standalone={standalone}
            restoredIndex={restored?.index}
            initialTab={
              diagnosticTab?.key === key
                ? diagnosticTab.tab
                : restored
                  ? "candidates"
                  : undefined
            }
            onTab={(tab) => setDiagnosticTab({ key, tab })}
            footer={footer}
            onLost={recheck}
          />
        ) : data.result ? (
          <>
            {!standalone && <Decision result={data.result} />}
            <ProcessingDetails result={data.result} turn={data.turn} />
            {historical && !sessionLost && (
              <p className="text-xs text-muted-foreground">
                {t("expiredLink")}
              </p>
            )}
          </>
        ) : (
          <p role="status">{label(data.state)}</p>
        )}
      </section>
      {onRelated && (
        <p className="capture-note">
          <Info aria-hidden="true" />
          {t("hint")}
        </p>
      )}
    </ActivityDetailBody>
  );
}
