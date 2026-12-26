import { useState } from "react";
import { ChevronRightIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import {
  Collapsible,
  CollapsibleContent,
  CollapsibleTrigger,
} from "@/components/ui/collapsible";
import type { AgentCallSummary } from "./activity-api";
import {
  activitySpanKey,
  type ActivitySpanIdentity,
} from "./activity-identity";
import { activityClock, activityTime } from "./activity-time";
import { activityToolCopy } from "./activity-tool-copy";
import { CallDeliveries } from "./CallDeliveries";

interface ActivityCallRowProps {
  call: AgentCallSummary;
  onOpenCall(
    identity: ActivitySpanIdentity,
    anchor: string,
    toolName: string,
  ): void;
}

const knowledgeReadTools = new Set([
  "context_bootstrap",
  "context_search",
  "session_recall",
  "context_get",
  "document_get",
]);

const outcomeTone = {
  succeeded: "ok",
  failed: "bad",
  canceled: "mid",
} as const;

/** Present one request and load its return events only when expanded. */
export function ActivityCallRow({ call, onOpenCall }: ActivityCallRowProps) {
  const { t, i18n } = useTranslation("activity");
  const locale = i18n.resolvedLanguage ?? i18n.language;
  const { startedAt, toolName, agentSource, outcome, traceId, spanId } = call;
  const identity = { traceId, spanId };
  const [open, setOpen] = useState(false);
  const anchor = activitySpanKey(identity);
  const triggerId = `${anchor}-trigger`;
  const expandable =
    outcome === "succeeded" && knowledgeReadTools.has(toolName);
  const tone = outcomeTone[outcome];
  const copy = activityToolCopy(t, toolName);
  const operation = copy.title ?? t("calls.unknownOperation");
  const description =
    copy.description ?? t("calls.unknownOperationDescription");
  const time = activityTime(startedAt, locale);

  const metadata = (
    <span className="activity-operation-meta">
      {operation !== toolName && <code>{toolName}</code>}
      <span className="activity-operation-source">
        {t("calls.rowSource", {
          source: agentSource ?? t("calls.unknownSource"),
        })}
      </span>
    </span>
  );
  const detailButton = (
    <button
      id={anchor}
      type="button"
      className="activity-detail-trigger"
      aria-haspopup="dialog"
      onClick={() =>
        onOpenCall(identity, expandable ? triggerId : anchor, toolName)
      }
    >
      <span className="activity-operation-title">
        {expandable ? t("detail.fullCall") : operation}
      </span>
      <span className="sr-only">
        {expandable ? `: ${operation}, ${time}` : `, ${time}`}
      </span>
      {!expandable && (
        <span className="activity-operation-description">{description}</span>
      )}
      {!expandable && metadata}
    </button>
  );

  const summary = (
    <>
      <time className="activity-entry-time" dateTime={startedAt} title={time}>
        {activityClock(startedAt, locale)}
      </time>
      <span
        className="activity-trace-marker"
        data-tone={tone}
        aria-hidden="true"
      />
      <span className="activity-trace-operation">
        {expandable ? (
          <>
            <span className="activity-operation-title">
              {operation}
              <ChevronRightIcon aria-hidden="true" />
            </span>
            <span className="activity-operation-description">
              {description}
            </span>
            {metadata}
          </>
        ) : (
          detailButton
        )}
      </span>
      <span className="activity-trace-result" data-tone={tone}>
        {t(`calls.outcomes.${outcome}`)}
      </span>
      <span className="activity-trace-duration">
        <span className="sr-only">{t("calls.duration")}: </span>
        {t("calls.milliseconds", {
          value: new Intl.NumberFormat(locale).format(call.durationMs),
        })}
      </span>
    </>
  );

  if (!expandable) {
    return (
      <li className="activity-trace-entry">
        <span className="activity-trace-row">{summary}</span>
      </li>
    );
  }

  return (
    <Collapsible asChild open={open} onOpenChange={setOpen}>
      <li className="activity-trace-entry">
        <CollapsibleTrigger asChild>
          <button id={triggerId} type="button" className="activity-trace-row">
            {summary}
          </button>
        </CollapsibleTrigger>
        <CollapsibleContent className="activity-disclosure" inert={!open}>
          <section className="activity-trace-expansion">
            <header>
              <h4>{t("detail.deliveries")}</h4>
              {detailButton}
            </header>
            <CallDeliveries inline identity={identity} />
          </section>
        </CollapsibleContent>
      </li>
    </Collapsible>
  );
}
