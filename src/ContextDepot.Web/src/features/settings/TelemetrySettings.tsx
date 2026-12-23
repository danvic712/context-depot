import { isAxiosError } from "axios";
import { RadioTowerIcon } from "lucide-react";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import { Button } from "@/components/ui/button";
import {
  Field,
  FieldDescription,
  FieldError,
  FieldGroup,
  FieldLabel,
  FieldLegend,
  FieldSet,
} from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { Spinner } from "@/components/ui/spinner";
import { Switch } from "@/components/ui/switch";
import { requestFailure, type RequestFailure } from "@/lib/request-failure";
import { SettingsSection } from "@/pages/settings/SettingsSection";
import { SettingsConflictRecovery } from "./SettingsConflictRecovery";
import { SettingsBodySkeleton } from "./SettingsBodySkeleton";
import { SettingsResourceState } from "./SettingsResourceState";
import {
  getTelemetrySettings,
  isTelemetryEndpoint,
  saveTelemetrySettings,
  type TelemetryCredentialChange,
  type TelemetrySettings as TelemetryConfiguration,
} from "./telemetry-settings-api";
import { useSettingsResource } from "./use-settings-resource";

/** System export is managed independently from local activity collection. */
export function TelemetrySettings() {
  const { t } = useTranslation();
  const resource = useSettingsResource(getTelemetrySettings);

  return (
    <SettingsSection
      id="telemetry"
      title={t("settingsTelemetryTitle")}
      detail={t("settingsTelemetryWhy")}
      icon={RadioTowerIcon}
    >
      <SettingsResourceState
        resource={resource}
        onRetry={resource.refresh}
        placeholder={<SettingsBodySkeleton section="telemetry" />}
      />
      {!resource.pending && !resource.error && resource.data && (
        <TelemetryForm initial={resource.data} onReload={resource.refresh} />
      )}
    </SettingsSection>
  );
}

/** Keep a replacement in the form only until its first submission or any destination edit. */
function TelemetryForm({
  initial,
  onReload,
}: {
  initial: TelemetryConfiguration;
  onReload: () => void;
}) {
  const { t } = useTranslation();
  const [confirmed, setConfirmed] = useState(initial);
  const [draft, setDraft] = useState(initial);
  const [credentialAction, setCredentialAction] =
    useState<TelemetryCredentialChange["credentialAction"]>("keep");
  const replacementInput = useRef<HTMLInputElement>(null);
  const [replacementError, setReplacementError] = useState(false);
  const [saving, setSaving] = useState(false);
  const [conflict, setConflict] = useState(false);
  const [failure, setFailure] = useState<RequestFailure>();
  const [submitted, setSubmitted] = useState(false);
  const [saved, setSaved] = useState(false);
  const request = useRef<AbortController | null>(null);
  useEffect(() => () => request.current?.abort(), []);

  const endpoint = draft.endpoint?.trim() || null;
  const endpointError = endpoint
    ? !isTelemetryEndpoint(endpoint)
    : draft.enabled;
  const signalsError =
    draft.enabled && !draft.tracesEnabled && !draft.metricsEnabled;
  const destinationChanged = endpoint !== confirmed.endpoint;
  const credentialRequired =
    destinationChanged &&
    confirmed.hasCredential &&
    credentialAction === "keep";

  /** Selecting another action never carries an earlier replacement value with it. */
  function chooseCredential(
    action: TelemetryCredentialChange["credentialAction"],
  ) {
    setCredentialAction(action);
    if (replacementInput.current) replacementInput.current.value = "";
    setReplacementError(false);
  }

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (request.current || conflict) return;
    setSubmitted(true);
    const replacement = replacementInput.current?.value ?? "";
    const invalidReplacement =
      credentialAction === "replace" && (!endpoint || !replacement.trim());
    setReplacementError(invalidReplacement);
    if (
      endpointError ||
      signalsError ||
      credentialRequired ||
      invalidReplacement
    )
      return;
    const controller = new AbortController();
    request.current = controller;
    setSaving(true);
    setFailure(undefined);
    setSaved(false);
    const credential: TelemetryCredentialChange =
      credentialAction === "replace"
        ? { credentialAction: "replace", credential: replacement }
        : { credentialAction };
    if (replacementInput.current) replacementInput.current.value = "";
    setSubmitted(false);
    try {
      const result = await saveTelemetrySettings(
        {
          enabled: draft.enabled,
          endpoint,
          tracesEnabled: draft.tracesEnabled,
          metricsEnabled: draft.metricsEnabled,
          revision: confirmed.revision,
          ...credential,
        },
        controller.signal,
      );
      if (!controller.signal.aborted) {
        setConfirmed(result);
        setDraft(result);
        chooseCredential("keep");
        setSaved(true);
      }
    } catch (error) {
      if (!controller.signal.aborted) {
        if (isAxiosError(error) && error.response?.status === 409) {
          setConflict(true);
          chooseCredential("keep");
        } else {
          setFailure(requestFailure(error));
          if (credential.credentialAction === "replace")
            setReplacementError(true);
        }
      }
    } finally {
      if (!controller.signal.aborted) {
        request.current = null;
        setSaving(false);
      }
    }
  }

  return (
    <>
      {conflict && (
        <>
          <RequestFeedback
            title={t("settingsTelemetryConflict")}
            description={t("settingsTelemetryConflictWhy")}
            compact
          />
          <SettingsConflictRecovery pending={false} onReload={onReload} />
        </>
      )}
      {failure && (
        <RequestFeedback
          title={t("settingsTelemetrySaveError")}
          failure={failure}
          compact
        />
      )}
      <form onSubmit={(event) => void save(event)} aria-busy={saving}>
        <FieldSet disabled={saving || conflict}>
          <FieldGroup className="gap-4">
            <Field orientation="horizontal">
              <FieldLabel htmlFor="telemetry-enabled">
                {t("settingsTelemetryEnable")}
              </FieldLabel>
              <Switch
                id="telemetry-enabled"
                pending={saving}
                disabled={conflict}
                checked={draft.enabled}
                onCheckedChange={(enabled) => setDraft({ ...draft, enabled })}
              />
            </Field>
            <FieldSet
              aria-describedby={
                submitted && signalsError
                  ? "telemetry-signals-error"
                  : undefined
              }
              className="gap-2"
            >
              <FieldLegend variant="label">
                {t("settingsTelemetrySignals")}
              </FieldLegend>
              <Field orientation="horizontal">
                <FieldLabel htmlFor="telemetry-traces">
                  {t("settingsTelemetryTraces")}
                </FieldLabel>
                <Switch
                  id="telemetry-traces"
                  pending={saving}
                  disabled={conflict}
                  checked={draft.tracesEnabled}
                  onCheckedChange={(tracesEnabled) =>
                    setDraft({ ...draft, tracesEnabled })
                  }
                />
              </Field>
              <Field orientation="horizontal">
                <FieldLabel htmlFor="telemetry-metrics">
                  {t("settingsTelemetryMetrics")}
                </FieldLabel>
                <Switch
                  id="telemetry-metrics"
                  pending={saving}
                  disabled={conflict}
                  checked={draft.metricsEnabled}
                  onCheckedChange={(metricsEnabled) =>
                    setDraft({ ...draft, metricsEnabled })
                  }
                />
              </Field>
              {submitted && signalsError && (
                <FieldError id="telemetry-signals-error">
                  {t("settingsTelemetrySignalsRequired")}
                </FieldError>
              )}
            </FieldSet>
            <Field>
              <FieldLabel htmlFor="telemetry-endpoint">
                {t("settingsTelemetryEndpoint")}
              </FieldLabel>
              <Input
                id="telemetry-endpoint"
                inputMode="url"
                autoComplete="off"
                maxLength={1024}
                value={draft.endpoint ?? ""}
                aria-invalid={submitted && endpointError}
                aria-describedby={
                  submitted && endpointError
                    ? "telemetry-endpoint-help telemetry-endpoint-error"
                    : "telemetry-endpoint-help"
                }
                onInput={(event) => {
                  setDraft({ ...draft, endpoint: event.currentTarget.value });
                  if (credentialAction === "replace") chooseCredential("keep");
                }}
              />
              <FieldDescription id="telemetry-endpoint-help">
                {t("settingsTelemetryEndpointWhy")}
              </FieldDescription>
              {submitted && endpointError && (
                <FieldError id="telemetry-endpoint-error">
                  {t("settingsTelemetryEndpointInvalid")}
                </FieldError>
              )}
            </Field>
            <FieldSet className="gap-3">
              <FieldLegend variant="label">
                {t("settingsTelemetryCredential")}
              </FieldLegend>
              <FieldDescription role="status">
                {t(
                  confirmed.hasCredential
                    ? "settingsTelemetryCredentialSaved"
                    : "settingsTelemetryCredentialUnset",
                )}
              </FieldDescription>
              <p className="flex flex-wrap gap-2">
                <Button
                  type="button"
                  variant="outline"
                  aria-pressed={credentialAction === "replace"}
                  onClick={() => chooseCredential("replace")}
                >
                  {t("settingsTelemetryReplace")}
                </Button>
                {confirmed.hasCredential && (
                  <Button
                    type="button"
                    variant="outline"
                    aria-pressed={credentialAction === "clear"}
                    onClick={() => chooseCredential("clear")}
                  >
                    {t("settingsTelemetryClear")}
                  </Button>
                )}
                {credentialAction !== "keep" && (
                  <Button
                    type="button"
                    variant="ghost"
                    onClick={() => chooseCredential("keep")}
                  >
                    {t("cancel")}
                  </Button>
                )}
              </p>
              {credentialRequired && (
                <FieldError>
                  {t("settingsTelemetryDestinationChanged")}
                </FieldError>
              )}
              {credentialAction === "clear" && (
                <FieldDescription>
                  {t("settingsTelemetryClearPending")}
                </FieldDescription>
              )}
              {credentialAction === "replace" && (
                <Field>
                  <FieldLabel htmlFor="telemetry-replacement">
                    {t("settingsTelemetryValue")}
                  </FieldLabel>
                  <Input
                    id="telemetry-replacement"
                    type="password"
                    autoComplete="new-password"
                    ref={replacementInput}
                    maxLength={4096}
                    aria-invalid={replacementError}
                    aria-describedby={
                      replacementError
                        ? "telemetry-credential-error"
                        : undefined
                    }
                    onInput={() => setReplacementError(false)}
                  />
                  {replacementError && (
                    <FieldError id="telemetry-credential-error">
                      {t("settingsTelemetryReplacementRequired")}
                    </FieldError>
                  )}
                </Field>
              )}
            </FieldSet>
          </FieldGroup>
          <footer className="flex flex-wrap items-center justify-between gap-3 border-t pt-4">
            <p role="status" className="text-sm text-muted-foreground">
              {saved && (
                <span className="block">{t("settingsTelemetrySaved")}</span>
              )}
              {t(
                confirmed.enabled
                  ? "settingsTelemetryConfigured"
                  : "settingsTelemetryOff",
              )}
            </p>
            <Button
              type="submit"
              disabled={saving || conflict || credentialRequired}
            >
              {saving && <Spinner aria-hidden="true" />}
              {t(saving ? "settingsSaving" : "settingsTelemetrySave")}
            </Button>
          </footer>
        </FieldSet>
      </form>
    </>
  );
}
