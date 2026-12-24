import { useState, useEffect } from "react";
import { useTranslation } from "react-i18next";
import { ChevronDown, RefreshCw } from "lucide-react";
import { Button } from "@/components/ui/button";
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import { Skeleton } from "@/components/ui/skeleton";
import { useSettingsResource } from "./use-settings-resource";
import { CaptureProcessing } from "./CaptureProcessing";
import { getOutcomes, getProcessing } from "./settings-api";

type Snapshot = Extract<
  Awaited<ReturnType<typeof getOutcomes>>,
  { enabled: true }
>;
type CountKey =
  | keyof NonNullable<Snapshot["withoutCreatedBreakdown"]>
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

/** Keep the count and label in one keyboard-operable control. */
function CountToggle({
  id,
  label,
  title = label,
  count,
  expanded,
  onToggle,
}: {
  id: string;
  label: string;
  title?: string;
  count: string;
  expanded: boolean;
  onToggle: () => void;
}) {
  return (
    <Button
      size="sm"
      variant="ghost"
      aria-controls={id}
      aria-label={`${title} ${count}`}
      aria-expanded={expanded}
      onClick={onToggle}
    >
      {label}
      <strong>{count}</strong>
      <ChevronDown aria-hidden="true" />
    </Button>
  );
}

function OutcomeCounts({ snapshot }: { snapshot: Snapshot }) {
  const { t, i18n } = useTranslation();
  const [expanded, setExpanded] = useState({ rejected: false, skipped: false });
  const [showBreakdown, setShowBreakdown] = useState(false);
  const breakdown = snapshot.withoutCreatedBreakdown;
  const {
    total: turns,
    withCreated,
    withoutCreated,
    ...remaining
  } = snapshot.turns;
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
  const unavailable = breakdown === null && (
    <p role="status">{t("captureBreakdownUnavailable")}</p>
  );
  if (!turns)
    return (
      <>
        <p>{t("captureOutcomeEmpty")}</p>
        {unavailable}
      </>
    );
  return (
    <>
      <section className="capture-counts">
        <section>
          <h4>
            {t("captureOutcomeTurns")} <strong>{format(turns)}</strong>
          </h4>
          <Counts values={{ withCreated }} />
          {breakdown && withoutCreated > 0 ? (
            <CountToggle
              id="capture-without-created"
              label={t("captureOutcome_withoutCreated")}
              count={format(withoutCreated)}
              expanded={showBreakdown}
              onToggle={() => setShowBreakdown(!showBreakdown)}
            />
          ) : (
            <Counts values={{ withoutCreated }} />
          )}
          <Counts values={remaining} />
        </section>
        {unavailable}
        {breakdown && withoutCreated > 0 && (
          <section
            id="capture-without-created"
            hidden={!showBreakdown}
            aria-label={t("captureOutcome_withoutCreated")}
          >
            <h4>{t("captureOutcome_withoutCreated")}</h4>
            <Counts values={breakdown} />
            <p className="basis-full">{t("captureBreakdownExplain")}</p>
          </section>
        )}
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
                  <CountToggle
                    key={key}
                    id={`capture-${key}`}
                    label={t(`captureOutcome_${key}`)}
                    title={title}
                    count={format(count)}
                    expanded={expanded[key]}
                    onToggle={() =>
                      setExpanded((prev) => ({ ...prev, [key]: !prev[key] }))
                    }
                  />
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

type OverviewProps = { onSnapshotCheck?: (consistent: boolean) => void };

function OutcomeSnapshot({ onSnapshotCheck }: OverviewProps) {
  const { t, i18n } = useTranslation();
  const { error, pending, data, refresh } = useSettingsResource(getOutcomes);
  const current = !pending && !error ? data : undefined;
  const queue = useSettingsResource(getProcessing);
  const processing = !queue.pending && !queue.error ? queue.data : undefined;
  const disabled = processing?.enabled === false || current?.enabled === false;
  useEffect(() => {
    if (disabled) onSnapshotCheck?.(false);
    else if (processing?.enabled && current?.enabled) onSnapshotCheck?.(true);
  }, [disabled, processing, current, onSnapshotCheck]);
  if (disabled)
    return (
      <section className="capture-processing" role="status">
        {t("captureHelpMismatch")}
        <Button
          variant="ghost"
          size="sm"
          onClick={() => {
            queue.refresh();
            refresh();
          }}
        >
          <RefreshCw />
          {t("memoryRefresh")}
        </Button>
      </section>
    );
  const forbidden = error?.kind === "forbidden";
  return (
    <>
      <CaptureProcessing
        resource={queue}
        emptyResults={current?.enabled && current.turns.total === 0}
      />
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
        ) : (
          <>
            <p>{t("captureOutcomeScope")}</p>
            <OutcomeCounts snapshot={current} />
          </>
        )}
      </section>
    </>
  );
}

/** Load with the enabled settings and discard the snapshot while the tab is hidden. */
export function CaptureOverview(props: OverviewProps) {
  const [visible, setVisible] = useState(() => !document.hidden);
  useEffect(() => {
    const update = () => setVisible(!document.hidden);
    document.addEventListener("visibilitychange", update);
    return () => document.removeEventListener("visibilitychange", update);
  }, []);
  return visible ? <OutcomeSnapshot {...props} /> : null;
}
