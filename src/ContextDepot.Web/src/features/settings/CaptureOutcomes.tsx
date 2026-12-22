import { useState, useEffect } from "react";
import { useTranslation } from "react-i18next";
import { ChevronDown, RefreshCw } from "lucide-react";
import { Button } from "@/components/ui/button";
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import { Skeleton } from "@/components/ui/skeleton";
import { useSettingsResource } from "./use-settings-resource";
import { getOutcomes } from "./settings-api";

type Snapshot = Extract<
  Awaited<ReturnType<typeof getOutcomes>>,
  { enabled: true }
>;
type CountKey =
  | keyof Snapshot["turns"]
  | keyof Snapshot["candidates"]
  | keyof Snapshot["rejectionReasons"]
  | keyof Snapshot["skipReasons"];

function Counts({
  values,
  reasons = false,
}: {
  values: Record<string, number>;
  reasons?: boolean;
}) {
  const { t, i18n } = useTranslation();
  const formatter = new Intl.NumberFormat(i18n.language);
  return Object.entries(values).map(([key, count]) =>
    reasons && !count ? null : (
      <dl key={key}>
        <dt>{t(`captureOutcome_${key as CountKey}` as const)}</dt>
        <dd>{formatter.format(count)}</dd>
      </dl>
    ),
  );
}

function OutcomeCounts({ snapshot }: { snapshot: Snapshot }) {
  const { t, i18n } = useTranslation();
  const [expanded, setExpanded] = useState({ rejected: false, skipped: false });
  const { total: turns, ...turnCounts } = snapshot.turns;
  const {
    total: candidates,
    created,
    reused,
    rejected,
    skipped,
  } = snapshot.candidates;
  const format = new Intl.NumberFormat(i18n.language).format;
  const groups = [
    {
      key: "rejected",
      count: rejected,
      title: t("captureOutcomeRejections"),
      values: snapshot.rejectionReasons,
    },
    {
      key: "skipped",
      count: skipped,
      title: t("captureOutcomeSkips"),
      values: snapshot.skipReasons,
    },
  ] as const;
  if (!turns) return <p>{t("captureOutcomeEmpty")}</p>;
  return (
    <>
      <section className="capture-counts">
        <section>
          <h4>
            {t("captureOutcomeTurns")} <strong>{format(turns)}</strong>
          </h4>
          <Counts values={turnCounts} />
        </section>
        <section className="capture-candidates">
          <h4>
            {t("captureOutcomeCandidates")}{" "}
            {candidates > 0 && <strong>{format(candidates)}</strong>}
          </h4>
          {candidates ? (
            <>
              <Counts values={{ created, reused }} />
              {groups.map(({ key, count, title }) =>
                count ? (
                  <Button
                    key={key}
                    size="sm"
                    variant="ghost"
                    aria-expanded={expanded[key]}
                    aria-controls={`capture-${key}`}
                    aria-label={`${title} ${format(count)}`}
                    onClick={() =>
                      setExpanded((prev) => ({ ...prev, [key]: !prev[key] }))
                    }
                  >
                    {t(`captureOutcome_${key}`)}
                    <strong>{format(count)}</strong>
                    <ChevronDown aria-hidden="true" />
                  </Button>
                ) : (
                  <Counts key={key} values={{ [key]: count }} />
                ),
              )}
            </>
          ) : (
            <p>{t("captureOutcomeNoDetails")}</p>
          )}
        </section>
        {groups.map(
          ({ key, count, title, values }) =>
            count > 0 && (
              <section
                className="capture-reasons"
                id={`capture-${key}`}
                key={key}
                hidden={!expanded[key]}
              >
                <h4>{title}</h4>
                <Counts reasons values={values} />
              </section>
            ),
        )}
      </section>
      <p>
        {expanded.skipped && `${t("captureOutcomeUnchanged")} `}
        {t("captureOutcomeExplain")}
      </p>
    </>
  );
}

function OutcomeSnapshot() {
  const { t, i18n } = useTranslation();
  const { error, pending, data, refresh } = useSettingsResource(getOutcomes);
  const current = !pending && !error ? data : undefined;
  const forbidden = error?.kind === "forbidden";
  return (
    <section
      className="capture-processing capture-outcomes"
      aria-labelledby="capture-outcomes-title"
      aria-busy={pending}
      aria-live="polite"
    >
      <header>
        <h3 id="capture-outcomes-title">{t("captureOutcomeTitle")}</h3>
        {current && (
          <time dateTime={current.asOf}>
            {new Date(current.asOf).toLocaleString(i18n.language)}
          </time>
        )}
        {!forbidden && (
          <Button
            variant="ghost"
            size="sm"
            aria-disabled={pending}
            onClick={pending ? undefined : refresh}
          >
            <RefreshCw />
            {t("memoryRefresh")}
          </Button>
        )}
      </header>
      {forbidden ? (
        <p role="alert">{t("captureOutcomeForbidden")}</p>
      ) : error ? (
        <RequestFeedback
          compact
          title={t("captureOutcomeFailure")}
          failure={error}
          onRetry={refresh}
          pending={pending}
        />
      ) : !current ? (
        <Skeleton as="span" className="block h-12 w-full" />
      ) : !current.enabled ? (
        <p>{t("memoryOff")}</p>
      ) : (
        <>
          <p>{t("captureOutcomeScope")}</p>
          <OutcomeCounts snapshot={current} />
        </>
      )}
    </section>
  );
}

/** Load with the enabled settings and discard the snapshot while the tab is hidden. */
export function CaptureOutcomes() {
  const [visible, setVisible] = useState(() => !document.hidden);
  useEffect(() => {
    const update = () => setVisible(!document.hidden);
    document.addEventListener("visibilitychange", update);
    return () => document.removeEventListener("visibilitychange", update);
  }, []);
  return visible ? <OutcomeSnapshot /> : null;
}
