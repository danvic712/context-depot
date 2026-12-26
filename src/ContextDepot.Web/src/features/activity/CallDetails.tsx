import { ArrowLeft, RotateCw, Timer, SquareTerminal } from "lucide-react";
import { useCallback, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import { Separator } from "@/components/ui/separator";
import { Button } from "@/components/ui/button";
import { ActivityDetailBody, ActivityDetailSheet } from "./ActivityDetailSheet";
import { ActivityDetailSkeleton } from "./activity-skeletons";
import { useRequestResource } from "@/hooks/use-request-resource";
import { CaptureDetail } from "./CaptureDetail";
import { CallDeliveries } from "./CallDeliveries";
import { activityTime } from "./activity-time";
import { getCallDetail, type AgentCallDetail } from "./activity-api";
import {
  activitySpanKey,
  type ActivitySpanIdentity,
} from "./activity-identity";
import { normalizeAgentSource } from "./activity-query";
import { CallOutcomeBadge } from "./CallOutcomeBadge";

interface CallDetailsProps {
  identity: ActivitySpanIdentity;
  /** Tool reported by the clicked row. Older history entries lack this hint. */
  toolName?: string;
  onClose(): void;
}

function errorCategoryKey(category: string | null) {
  switch (category) {
    case "invalidArgument":
    case "workspaceDenied":
    case "notFound":
    case "conflict":
    case "toolError":
      return `detail.failure.${category}` as const;
    default:
      return "detail.failure.generic";
  }
}

/** Shows a call independently of the background selection, plus its successful deliveries. */
export function CallDetails({
  identity: { traceId, spanId },
  toolName,
  onClose,
}: CallDetailsProps) {
  const { t } = useTranslation("activity");
  const { t: common } = useTranslation();
  const [attempt, setAttempt] = useState(0);
  const identity = useMemo(() => ({ traceId, spanId }), [traceId, spanId]);
  const load = useCallback(
    (signal: AbortSignal) => getCallDetail(identity, signal),
    [identity],
  );
  const {
    data: call,
    error,
    pending,
  } = useRequestResource(
    `activity-call:${activitySpanKey({ traceId, spanId })}`,
    attempt,
    load,
  );
  const heading = t("detail.title");
  const summary = call && <CallSummary call={call} />;
  const recovery = error?.retryable ? (
    <Button
      variant="outline"
      disabled={pending}
      onClick={() => setAttempt((value) => value + 1)}
    >
      <RotateCw aria-hidden="true" />
      {common(pending ? "requestRetrying" : "retry")}
    </Button>
  ) : error?.kind === "notFound" ? (
    <Button variant="outline" onClick={onClose}>
      <ArrowLeft aria-hidden="true" />
      {t("detail.back")}
    </Button>
  ) : null;
  return (
    <ActivityDetailSheet heading={heading} onClose={onClose} routeRestoresFocus>
      {!error && (call?.toolName ?? toolName) === "session_capture" ? (
        <CaptureDetail target={identity}>
          {summary ?? (
            <ActivityDetailSkeleton label={t("detail.loading")} summaryOnly />
          )}
        </CaptureDetail>
      ) : (
        <ActivityDetailBody label={heading} actions={recovery}>
          {error ? (
            <RequestFeedback
              title={t(
                error.kind === "notFound"
                  ? "detail.notFound"
                  : "detail.loadError",
              )}
              failure={error}
              pending={pending}
            />
          ) : !call ? (
            <ActivityDetailSkeleton label={t("detail.loading")} />
          ) : (
            <>
              {summary}
              <section className="space-y-2">
                <h3 className="font-semibold">{t("detail.deliveries")}</h3>
                {call.outcome === "succeeded" ? (
                  <CallDeliveries identity={{ traceId, spanId }} />
                ) : (
                  <p className="text-sm text-muted-foreground">
                    {t("detail.noDeliveries")}
                  </p>
                )}
              </section>
            </>
          )}
        </ActivityDetailBody>
      )}
    </ActivityDetailSheet>
  );
}

function CallSummary({ call }: { call: AgentCallDetail }) {
  const { t, i18n } = useTranslation("activity");
  const locale = i18n.resolvedLanguage ?? i18n.language;
  const agentSource = normalizeAgentSource(call.agentSource ?? "");
  return (
    <>
      <section className="activity-call-summary">
        <header>
          <h3>
            <SquareTerminal
              aria-hidden="true"
              className="size-4 shrink-0 text-muted-foreground"
            />
            <span className="sr-only">{t("calls.tool")} </span>
            <code>{call.toolName}</code>
          </h3>
          <span className="inline-flex flex-wrap items-center gap-2">
            <span className="inline-flex items-center gap-1 text-xs text-muted-foreground">
              <Timer aria-hidden="true" className="size-3.5" />
              <span className="sr-only">{t("calls.duration")} </span>
              {t("calls.milliseconds", {
                value: new Intl.NumberFormat(locale).format(call.durationMs),
              })}
            </span>
            <span>
              <span className="sr-only">{t("calls.outcome")} </span>
              <CallOutcomeBadge outcome={call.outcome} />
            </span>
          </span>
        </header>
        {call.outcome !== "succeeded" && (
          <p className="text-sm text-muted-foreground">
            {t(
              call.outcome === "canceled"
                ? "detail.canceled"
                : errorCategoryKey(call.errorCategory),
            )}
          </p>
        )}
        <dl className="activity-detail-facts">
          <dt>{t("calls.time")}</dt>
          <dd>
            <time dateTime={call.startedAt}>
              {activityTime(call.startedAt, locale)}
            </time>
          </dd>
          <dt>{t("calls.agentSource")}</dt>
          <dd>
            {agentSource && agentSource !== "unknown"
              ? t("detail.declaredSource", { source: agentSource })
              : t("calls.unknownSource")}
          </dd>
          <dt>{t("calls.accessKey")}</dt>
          <dd>{call.accessKey.label ?? t("calls.historicalKey")}</dd>
        </dl>
      </section>
      <Separator />
    </>
  );
}
