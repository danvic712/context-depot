import type { ReactNode } from "react";
import { ChevronRightIcon } from "lucide-react";
import { useLoadingLabels } from "@/hooks/use-loading-labels";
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
    field: "enableWorkspaceRecovery",
    id: "workspace-recovery",
    label: "settingsWorkspaceRecovery",
    scope: "settingsWorkspaceRecoveryScope",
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
      busy: boolean;
      /** Render a loaded switch. Unavailable evidence may still be switched off, independently of a pending save. */
      control: (options: {
        field: SessionSettingSwitch;
        id: string;
        checked: boolean;
        unavailable: boolean;
      }) => ReactNode;
      children: ReactNode;
    };

/** Keep all switches and the translated guidance in the same layout while the route loads. */
export function SessionMemoryFields(props: Props) {
  const { t, ready } = useLoadingLabels();
  const data = props.placeholder ? undefined : props.data;
  const busy = props.placeholder || props.busy;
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
              {/* Reserve the 15.5em status slot beside the label before translations load. */}
              {text(ready ? t(state) : "\u2002".repeat(31))}
            </span>
          </span>
          <p id={id + "-scope"} className="settings-session-memory-scope">
            {text(t(unavailable ? "settingsReviewEvidenceRecovery" : scope))}
          </p>
        </header>
        {!props.placeholder && checked !== undefined ? (
          props.control({ field, id, checked, unavailable })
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
      {!props.placeholder && props.children}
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
