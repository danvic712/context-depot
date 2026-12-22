import { CaptureOutcomes } from "./CaptureOutcomes";
import { CaptureProcessing } from "./CaptureProcessing";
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
    field: "allowCaptureEvidence",
    id: "review-evidence",
    label: "settingsReviewEvidenceEnable",
    scope: "settingsReviewEvidenceScope",
  },
] as const;

type Props =
  | { placeholder: true }
  | {
      placeholder?: false;
      data: AgentSessionSettings | undefined;
      busy: boolean;
      onChange: (field: SessionSettingSwitch, enabled: boolean) => void;
    };

/** Keep both switches and the translated guidance in the same layout while the route loads. */
export function SessionMemoryFields(props: Props) {
  const { t } = useTranslation(undefined, { useSuspense: false });
  const data = props.placeholder ? undefined : props.data;
  const busy = props.placeholder || props.busy;
  const text = (value: string) =>
    props.placeholder ? (
      <span className="settings-placeholder-text">{value}</span>
    ) : (
      value
    );

  return (
    <>
      {switches.map(({ field, id, label, scope }) => {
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
                  {text(t(state))}
                </span>
              </span>
              <p id={id + "-scope"} className="settings-session-memory-scope">
                {text(
                  t(unavailable ? "settingsReviewEvidenceRecovery" : scope),
                )}
              </p>
            </header>
            {!props.placeholder && checked !== undefined ? (
              <Switch
                id={id + "-enabled"}
                checked={checked}
                disabled={busy || (unavailable && !checked)}
                aria-describedby={id + "-state " + id + "-scope"}
                onCheckedChange={(value) => props.onChange(field, value)}
              />
            ) : busy ? (
              <SettingsSwitchSkeleton />
            ) : null}
          </section>
        );
      })}
      {data &&
        !props.placeholder &&
        !props.busy &&
        (data.enabled ? (
          <>
            <CaptureProcessing />
            <CaptureOutcomes />
          </>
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
