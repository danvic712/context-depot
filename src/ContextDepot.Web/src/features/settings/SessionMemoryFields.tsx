import { CaptureOverview } from "./CaptureOverview";
import { ChevronRightIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Switch } from "@/components/ui/switch";
import { SettingsSwitchSkeleton } from "./SettingsBodySkeleton";
import type {
  AgentSessionSettings,
  SessionSettingSwitch,
} from "./settings-api";

const switches = [
  {
    field: "enabled",
    id: "session-memory",
    label: "settingsSessionMemoryEnable",
    scope: "settingsSessionMemoryScope",
  },
  {
    field: "enableInlineProjectRouting",
    id: "inline-project-routing",
    label: "settingsInlineProjectRoutingEnable",
    scope: "settingsInlineProjectRoutingScope",
  },
  {
    field: "allowCaptureEvidence",
    id: "review-evidence",
    label: "settingsReviewEvidenceEnable",
    scope: "settingsReviewEvidenceScope",
  },
  {
    field: "allowActivityEvidence",
    id: "activity-evidence",
    label: "settingsAllowActivityEvidence",
    scope: "settingsAllowActivityEvidenceScope",
  },
] as const;

const qualitySwitches = [
  {
    field: "enableShortSummaries",
    id: "short-summaries",
    label: "settingsEnableShortSummaries",
    scope: "settingsEnableShortSummariesScope",
  },
  {
    field: "enableDecisionReview",
    id: "decision-review",
    label: "settingsEnableDecisionReview",
    scope: "settingsEnableDecisionReviewScope",
  },
  {
    field: "enableQuoteRecovery",
    id: "quote-recovery",
    label: "settingsEnableQuoteRecovery",
    scope: "settingsEnableQuoteRecoveryScope",
  },
  {
    field: "enableEvidenceIds",
    id: "evidence-ids",
    label: "settingsEnableEvidenceIds",
    scope: "settingsEnableEvidenceIdsScope",
  },
  {
    field: "enableIndependentAttributes",
    id: "independent-attributes",
    label: "settingsEnableIndependentAttributes",
    scope: "settingsEnableIndependentAttributesScope",
  },
  {
    field: "enableVectorGapRecovery",
    id: "vector-gap-recovery",
    label: "settingsEnableVectorGapRecovery",
    scope: "settingsEnableVectorGapRecoveryScope",
  },
] as const;

type Props =
  | { placeholder: true }
  | {
      placeholder?: false;
      data: AgentSessionSettings | undefined;
      pending: boolean;
      saving: SessionSettingSwitch | undefined;
      onSnapshotCheck: (consistent: boolean) => void;
      onChange: (field: SessionSettingSwitch, enabled: boolean) => void;
    };

/** Keep all switches and the translated guidance in the same layout while the route loads. */
export function SessionMemoryFields(props: Props) {
  const { t } = useTranslation(undefined, { useSuspense: false });
  const data = props.placeholder ? undefined : props.data;
  const busy = props.placeholder || props.pending || props.saving !== undefined;
  const text = (value: string) =>
    props.placeholder ? (
      <span className="settings-placeholder-text">{value}</span>
    ) : (
      value
    );

  const renderSwitch = ({
    field,
    id,
    label,
    scope,
  }: (typeof switches)[number] | (typeof qualitySwitches)[number]) => {
    const unavailable =
      field === "allowCaptureEvidence" &&
      data?.captureEvidenceAvailable === false;
    const checked = data?.[field];
    // Native disabled would drop keyboard focus on the switch that initiated the save.
    const savingHere =
      !props.placeholder &&
      props.saving === field &&
      field !== "enabled" &&
      field !== "allowCaptureEvidence";
    const state = unavailable
      ? "settingsReviewEvidenceUnavailable"
      : checked === undefined
        ? "settingsSessionMemoryUnknown"
        : checked
          ? "settingsSessionMemoryOn"
          : "settingsSessionMemoryOff";
    return (
      <section
        key={id}
        className="settings-session-memory-toggle"
        aria-busy={busy}
        aria-labelledby={id + "-label"}
      >
        <header>
          <span className="settings-session-memory-label">
            <label id={id + "-label"} htmlFor={id + "-enabled"}>
              {text(t(label))}
            </label>
            <span
              id={id + "-state"}
              className="settings-session-memory-state"
              data-unavailable={unavailable || undefined}
              role="status"
            >
              {text(t(state))}
            </span>
          </span>
          <p id={id + "-scope"} className="settings-session-memory-scope">
            {text(t(unavailable ? "settingsReviewEvidenceRecovery" : scope))}
          </p>
        </header>
        {!props.placeholder && checked !== undefined ? (
          <Switch
            id={id + "-enabled"}
            checked={checked}
            pending={busy && !savingHere}
            aria-disabled={savingHere || undefined}
            onClick={savingHere ? (event) => event.preventDefault() : undefined}
            className={savingHere ? "cursor-wait" : undefined}
            disabled={unavailable && !checked}
            aria-describedby={id + "-state " + id + "-scope"}
            onCheckedChange={(value) => props.onChange(field, value)}
          />
        ) : busy ? (
          <SettingsSwitchSkeleton />
        ) : null}
      </section>
    );
  };
  return (
    <>
      {switches.map(renderSwitch)}
      <section
        className="settings-capture-quality"
        aria-labelledby="capture-quality-title"
      >
        <h3 id="capture-quality-title">{text(t("settingsCaptureQuality"))}</h3>
        <section className="settings-capture-quality-fields">
          {qualitySwitches.map(renderSwitch)}
        </section>
      </section>
      {data &&
        !props.placeholder &&
        props.saving !== "enabled" &&
        props.saving !== "allowCaptureEvidence" &&
        (data.enabled ? (
          <CaptureOverview onSnapshotCheck={props.onSnapshotCheck} />
        ) : (
          <p>{t("memoryOff")}</p>
        ))}
      <section className="settings-session-memory-guidance">
        <section aria-labelledby="session-memory-disabled-title">
          <h3 id="session-memory-disabled-title">
            {text(t("settingsSessionMemoryDisabledTitle"))}
          </h3>
          <p>{text(t("settingsSessionMemoryDisabledWhy"))}</p>
        </section>
        <section aria-labelledby="session-memory-requirements-title">
          <h3 id="session-memory-requirements-title">
            {text(t("settingsSessionMemoryRequirementsTitle"))}
          </h3>
          <p>{text(t("settingsSessionMemoryRequirements"))}</p>
          <a
            className="settings-text-link settings-session-memory-link"
            href={props.placeholder ? undefined : "#inference"}
          >
            {text(t("settingsSessionMemoryInference"))}
            <ChevronRightIcon aria-hidden="true" />
          </a>
        </section>
      </section>
    </>
  );
}
