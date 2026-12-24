import { useCallback, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import { Button } from "@/components/ui/button";
import { Separator } from "@/components/ui/separator";
import {
  Sheet,
  SheetClose,
  SheetContent,
  SheetHeader,
  SheetTitle,
} from "@/components/ui/sheet";
import { ActivityDetailSkeleton } from "./activity-skeletons";
import { useRequestResource } from "@/hooks/use-request-resource";
import { CaptureDetail } from "./CaptureDetail";
import { CallDeliveries } from "./CallDeliveries";
import { activityTime } from "./activity-time";
import { getCallDetail } from "./activity-api";
import {
  activitySpanKey,
  type ActivitySpanIdentity,
} from "./activity-identity";
import { normalizeAgentSource } from "./activity-query";
import { CallOutcomeBadge } from "./CallOutcomeBadge";

interface CallDetailsProps {
  identity: ActivitySpanIdentity;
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
  onClose,
}: CallDetailsProps) {
  const { t, i18n } = useTranslation("activity");
  const locale = i18n.resolvedLanguage ?? i18n.language;
  const [attempt, setAttempt] = useState(0);
  const title = useRef<HTMLHeadingElement>(null);
  const load = useCallback(
    (signal: AbortSignal) => getCallDetail({ traceId, spanId }, signal),
    [traceId, spanId],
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
  const agentSource = normalizeAgentSource(call?.agentSource ?? "");

  return (
    <Sheet
      open
      onOpenChange={(open) => {
        if (!open) onClose();
      }}
    >
      <SheetContent
        showCloseButton={false}
        aria-describedby={undefined}
        className="w-full gap-0 border-l-0 bg-popover text-popover-foreground sm:max-w-none md:w-[32rem] md:border-l"
        onOpenAutoFocus={(event) => {
          event.preventDefault();
          title.current?.focus();
        }}
        onCloseAutoFocus={(event) => {
          // There is no SheetTrigger: the owning route resolves the current background anchor.
          event.preventDefault();
        }}
      >
        <SheetHeader className="flex-row flex-wrap items-center justify-between gap-3 border-b">
          <SheetTitle
            ref={title}
            tabIndex={-1}
            className="rounded-sm text-lg focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
          >
            {t("detail.title")}
          </SheetTitle>
          <SheetClose asChild>
            <Button type="button" variant="outline" className="min-h-11">
              {t("detail.close")}
            </Button>
          </SheetClose>
        </SheetHeader>
        <section
          aria-label={t("detail.title")}
          className="min-h-0 flex-1 space-y-5 overflow-y-auto px-4 py-4"
        >
          {error ? (
            <RequestFeedback
              title={t(
                error.kind === "notFound"
                  ? "detail.notFound"
                  : "detail.loadError",
              )}
              failure={error}
              pending={pending}
              onRetry={() => setAttempt((value) => value + 1)}
              recoveryAction={
                error.kind === "notFound"
                  ? { label: t("detail.back"), onClick: onClose }
                  : undefined
              }
              className="[&_button]:min-h-11"
            />
          ) : !call ? (
            <ActivityDetailSkeleton label={t("detail.loading")} />
          ) : (
            <>
              <dl className="grid grid-cols-[minmax(0,1fr)_minmax(0,2fr)] items-start gap-x-3 gap-y-2 text-sm [overflow-wrap:anywhere] [&>dt]:text-muted-foreground">
                <dt>{t("calls.time")}</dt>
                <dd>
                  <time dateTime={call.startedAt}>
                    {activityTime(call.startedAt, locale)}
                  </time>
                </dd>
                <dt>{t("calls.tool")}</dt>
                <dd>{call.toolName}</dd>
                <dt>{t("calls.agentSource")}</dt>
                <dd>
                  {agentSource && agentSource !== "unknown"
                    ? t("detail.declaredSource", { source: agentSource })
                    : t("calls.unknownSource")}
                </dd>
                <dt>{t("calls.accessKey")}</dt>
                <dd>{call.accessKey.label ?? t("calls.historicalKey")}</dd>
                <dt>{t("calls.outcome")}</dt>
                <dd>
                  <CallOutcomeBadge outcome={call.outcome} />
                  {call.outcome !== "succeeded" && (
                    <p className="mt-1 text-muted-foreground">
                      {t(
                        call.outcome === "canceled"
                          ? "detail.canceled"
                          : errorCategoryKey(call.errorCategory),
                      )}
                    </p>
                  )}
                </dd>
                <dt>{t("calls.duration")}</dt>
                <dd>
                  {t("calls.milliseconds", {
                    value: new Intl.NumberFormat(locale).format(
                      call.durationMs,
                    ),
                  })}
                </dd>
              </dl>
              <Separator />
              {call.toolName === "session_capture" ? (
                <CaptureDetail target={call} />
              ) : (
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
              )}
            </>
          )}
        </section>
      </SheetContent>
    </Sheet>
  );
}
