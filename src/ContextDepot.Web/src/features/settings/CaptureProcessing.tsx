import { Link } from "react-router";
import { Fragment, useState } from "react";
import { useTranslation } from "react-i18next";
import { RefreshCw } from "lucide-react";
import { Button } from "@/components/ui/button";
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import { Skeleton } from "@/components/ui/skeleton";
import type { Resource } from "@/hooks/use-request-resource";
import type { getProcessing } from "./settings-api";

const states = [
  ["queued", "memoryQueued"],
  ["processing", "memoryRunning"],
  ["deferred", "memoryDeferred"],
] as const;

/** Keep operational counts independent from saved switches and review permissions. */
export function CaptureProcessing({
  emptyResults,
  resource,
}: {
  resource: Resource<Awaited<ReturnType<typeof getProcessing>>> & {
    refresh: () => void;
  };
  emptyResults?: boolean;
}) {
  const [expanded, setExpanded] = useState(false);
  const { t: activity } = useTranslation("activity");
  const { t, i18n } = useTranslation();
  const data = resource.error || resource.pending ? undefined : resource.data;
  const waiting =
    data?.enabled && data.queued + data.processing + data.deferred > 0;
  return (
    <section
      className="capture-processing"
      aria-labelledby="capture-progress-title"
    >
      <header>
        <h3 id="capture-progress-title">{t("memoryProcessing")}</h3>
        {data && (
          <time dateTime={data.asOf}>
            {new Date(data.asOf).toLocaleString(i18n.language)}
          </time>
        )}
        <Button
          variant="ghost"
          size="sm"
          disabled={resource.pending}
          onClick={resource.refresh}
        >
          <RefreshCw />
          {t("memoryRefresh")}
        </Button>
      </header>
      <section aria-live="polite" aria-busy={resource.pending}>
        {resource.error ? (
          <RequestFeedback
            title={t("memoryFailure")}
            failure={resource.error}
            onRetry={resource.refresh}
            pending={resource.pending}
            compact
          />
        ) : data?.enabled === false ? (
          <p>{t("memoryOff")}</p>
        ) : (
          <>
            <p>{t("memoryQueueScope")}</p>
            <dl className="capture-queue">
              {states.map(([key, label]) => (
                <Fragment key={key}>
                  <dt>{t(label)}</dt>
                  <dd>
                    {data ? (
                      t("memoryTurns", { count: data[key] })
                    ) : (
                      <Skeleton as="span" className="block h-5 w-12" />
                    )}
                  </dd>
                </Fragment>
              ))}
            </dl>
            <p>
              {data &&
                data.queued + data.processing + data.deferred === 0 &&
                `${t("memoryEmpty")} `}
              {t("memoryReceipt")}
              <Button
                variant="link"
                size="sm"
                aria-controls="capture-help"
                aria-expanded={expanded}
                onClick={() => setExpanded(!expanded)}
              >
                {t("captureHelp")}
              </Button>
            </p>
            <section id="capture-help" hidden={!expanded}>
              {data?.enabled &&
                (waiting ? (
                  <p>{t("captureHelpPending")}</p>
                ) : emptyResults ? (
                  <p>{t("captureHelpEmpty")}</p>
                ) : null)}
              <ol className="list-decimal ps-5">
                <li>{t("captureHelpConnection")}</li>
                <li>
                  {t("captureHelpReceipt")}{" "}
                  <Link
                    className="text-primary underline"
                    to="/activity"
                    state={{ captures: true }}
                  >
                    {activity("capture.sessions")}
                  </Link>
                </li>
                <li>{t("captureHelpExcluded")}</li>
                <li>{t("captureHelpRead")}</li>
              </ol>
            </section>
          </>
        )}
      </section>
    </section>
  );
}
