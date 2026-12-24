import { useCallback, useState } from "react";
import { useLocation, useNavigate } from "react-router";
import { RefreshCw, ChevronRight } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Badge } from "@/components/ui/badge";
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import { ActivityListPagination } from "./ActivityListPagination";
import { useRequestResource } from "@/hooks/use-request-resource";
import { captureDetail, captureTurns, type Round } from "./capture-api";
import type { ActivitySpanIdentity } from "./activity-identity";

import { useCaptureText } from "./use-capture-text";
/** The same outcome rendering is used for archived snapshots and live rounds. */
function Result({ result, turn }: { result: Round["result"]; turn?: Round }) {
  const { t, label, time } = useCaptureText();
  return (
    <section className="space-y-3 text-sm [overflow-wrap:anywhere]">
      <p className="flex flex-wrap items-center gap-2">
        <Badge variant="secondary">{label(result.status)}</Badge>
        {result.reason && <strong>{label(result.reason)}</strong>}
        {Boolean(result.createdCount) &&
          t("added", { count: result.createdCount })}
        {Boolean(result.reusedCount) &&
          t("reusedCount", { count: result.reusedCount })}
      </p>
      {result.candidates.some((c) => c.outcome === "skipped") && (
        <p>{t("unchanged")}</p>
      )}
      <dl className="grid grid-cols-[minmax(0,1fr)_minmax(0,2fr)] gap-2 [&>dt]:text-muted-foreground">
        {turn && (
          <>
            <dt>{t("space")}</dt>
            <dd>{turn.workspaceLabel ?? t("unbound")}</dd>
            <dt>{t("received")}</dt>
            <dd>{time(turn.receivedAt)}</dd>
            <dt>{t("phases")}</dt>
            <dd>{turn.phases.map(label).join(" · ")}</dd>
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
        <>
          <h4 className="font-medium">{t("candidates")}</h4>
          <ol className="divide-y rounded-md bg-muted/60">
            {result.candidates.map((c) => (
              <li
                key={c.index}
                className="flex flex-wrap items-center gap-2 p-3"
              >
                {t("candidate", { number: c.index + 1 })}
                <Badge variant="outline">{label(c.outcome)}</Badge>
                {c.reason && label(c.reason)}
              </li>
            ))}
          </ol>
        </>
      )}
    </section>
  );
}

/** Fetch only expanded sessions, resolving the correct page when entered from a call. */
export function CaptureRounds({
  sessionRef,
  focus,
  onOpen,
}: {
  sessionRef: string;
  focus?: string;
  onOpen?: (ref: string) => void;
}) {
  const { t, label, time } = useCaptureText();
  const [paging, setPaging] = useState({ page: 1, size: 12, focus });
  const [attempt, retry] = useState(0);
  const [selected, select] = useState<string>();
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
  if (error)
    return (
      <RequestFeedback
        compact
        title={t("error")}
        failure={error}
        onRetry={() => retry((a) => a + 1)}
      />
    );
  if (!data) return <p role="status">…</p>;
  const page = data.data;
  if (!page) return <p>{t("disabled")}</p>;
  return (
    <section className="rounded-md bg-muted/50 p-2 text-sm">
      <ol className="divide-y">
        {page.items.map((round, index) => {
          const current = selected
            ? selected === round.turnRef
            : index === data.focusIndex;
          return (
            <li key={round.turnRef}>
              <button
                type="button"
                ref={(element) => {
                  if (element && !selected && current) element.focus();
                }}
                aria-current={current || undefined}
                className="flex min-h-11 w-full flex-wrap items-center gap-2 rounded px-2 py-2 text-start hover:bg-accent aria-current:bg-accent focus-visible:ring-2"
                onClick={() =>
                  onOpen
                    ? onOpen(round.turnRef)
                    : select(current ? "closed" : round.turnRef)
                }
              >
                <time className="text-muted-foreground">
                  {time(round.receivedAt)}
                </time>
                <span>{round.workspaceLabel ?? t("unbound")}</span>
                <Badge variant={round.matched ? "default" : "secondary"}>
                  {label(round.result.status)}
                </Badge>
                {round.result.reason && label(round.result.reason)}
                <ChevronRight className="ms-auto size-4" aria-hidden="true" />
              </button>
              {current && !onOpen && (
                <Result result={round.result} turn={round} />
              )}
            </li>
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

/** Load by immutable call identity or an in-memory turn reference. Never resubmit a capture. */
export function CaptureDetail({
  target,
}: {
  target: ActivitySpanIdentity | string;
}) {
  const { t, label } = useCaptureText();
  const navigate = useNavigate(),
    location = useLocation();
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
  const session = typeof target !== "string" && location.state?.captureDrill;
  return (
    <section className="space-y-4" aria-busy={pending}>
      <header className="flex flex-wrap items-center justify-between gap-1">
        <h3 className="font-semibold">
          {session ? t("sessions") : t("title")}
        </h3>
        {session ? (
          <Button
            variant="link"
            className="min-h-11"
            onClick={() => void navigate(-1)}
          >
            {t("back")}
          </Button>
        ) : (
          <Button
            variant="ghost"
            className="min-h-11"
            disabled={pending}
            onClick={() => refresh((a) => a + 1)}
          >
            <RefreshCw />
            {t("refresh")}
          </Button>
        )}
      </header>
      {error ? (
        <RequestFeedback
          compact
          title={t("error")}
          failure={error}
          onRetry={() => refresh((a) => a + 1)}
        />
      ) : !data ? (
        <p role="status">…</p>
      ) : session && data.sessionRef ? (
        <CaptureRounds sessionRef={data.sessionRef} focus={data.turnRef} />
      ) : data.result ? (
        <>
          {data.state === "final" && !data.turn && (
            <p className="text-sm text-muted-foreground">
              <Badge variant="outline">{t("history")}</Badge> {t("expiredLink")}
            </p>
          )}
          <Result result={data.result} turn={data.turn} />
          {data.sessionRef && !session && (
            <Button
              variant="link"
              className="min-h-11 px-0"
              onClick={() =>
                void navigate(location.pathname, {
                  state: { ...location.state, captureDrill: true },
                  preventScrollReset: true,
                })
              }
            >
              {t("show")} →
            </Button>
          )}
        </>
      ) : (
        <p role="status">{label(data.state)}</p>
      )}
    </section>
  );
}
