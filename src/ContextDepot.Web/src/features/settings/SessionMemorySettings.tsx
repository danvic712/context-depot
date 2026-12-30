import { useEffect, useRef, useState } from "react";
import { BrainIcon, CheckIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import { useReviewSummary } from "@/features/reviews/summary-context";
import { Spinner } from "@/components/ui/spinner";
import { SettingsSection } from "@/pages/settings/SettingsSection";
import { requestFailure, type RequestFailure } from "@/lib/request-failure";
import {
  getAgentSessionSettings,
  saveAgentSessionSettings,
  type AgentSessionSettings,
  type SessionSettingSwitch,
} from "./settings-api";
import { Switch } from "@/components/ui/switch";
import { CaptureOverview } from "./CaptureOverview";
import { SessionMemoryFields } from "./SessionMemoryFields";
import { SettingsResourceState } from "./SettingsResourceState";
import { useSettingsResource } from "./use-settings-resource";

import { AppSelect } from "@/components/ui/AppSelect";
import {
  AlertDialog,
  AlertDialogContent,
  AlertDialogHeader,
  AlertDialogTitle,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogAction,
  AlertDialogCancel,
} from "@/components/ui/alert-dialog";

export function SessionMemorySettings() {
  const { t } = useTranslation();
  const { refresh: refreshReviews } = useReviewSummary();
  const resource = useSettingsResource(getAgentSessionSettings);
  const [saved, setSaved] = useState<AgentSessionSettings>();
  const [saving, setSaving] = useState<
    SessionSettingSwitch | "workspaceRecoveryHours"
  >();
  const [confirm, setConfirm] = useState(false);
  const [saveError, setSaveError] = useState<RequestFailure>();
  const request = useRef<AbortController | null>(null);
  useEffect(() => () => request.current?.abort(), []);

  const data =
    resource.pending || resource.error ? undefined : (saved ?? resource.data);
  const busy = saving !== undefined || resource.pending;
  const lastAccess = useRef<boolean | undefined>(undefined);
  const effectiveAccess =
    data && data.allowCaptureEvidence && data.captureEvidenceAvailable;
  // A failed PUT may have committed. Reconcile counts on the following successful GET too.
  useEffect(() => {
    if (effectiveAccess === undefined) return;
    if (
      lastAccess.current !== undefined &&
      lastAccess.current !== effectiveAccess
    )
      refreshReviews();
    lastAccess.current = effectiveAccess;
  }, [effectiveAccess, refreshReviews]);
  // One automatic reconciliation per disagreement, even if both snapshots remain stale.
  const checkedMismatch = useRef(false);
  function reconcileSnapshots(consistent: boolean) {
    if (consistent) checkedMismatch.current = false;
    else if (!checkedMismatch.current && !request.current) {
      checkedMismatch.current = true;
      reload();
    }
  }
  function reload() {
    setSaved(undefined);
    resource.refresh();
  }
  async function toggle(
    field: SessionSettingSwitch | "workspaceRecoveryHours",
    enabled: boolean | number,
  ) {
    if (request.current || !data) return;
    const controller = new AbortController();
    request.current = controller;
    setSaving(field);
    setSaveError(undefined);
    try {
      const result = await saveAgentSessionSettings(
        enabled,
        controller.signal,
        field,
      );
      if (!controller.signal.aborted) setSaved(result);
    } catch (error) {
      if (!controller.signal.aborted) {
        setSaveError(requestFailure(error));
        reload();
      }
    } finally {
      if (!controller.signal.aborted) {
        request.current = null;
        setSaving(undefined);
      }
    }
  }
  return (
    <SettingsSection
      id="session-memory"
      title={t("settingsSessionMemoryTitle")}
      detail={t("settingsSessionMemoryWhy")}
      icon={BrainIcon}
      action={
        <span className="settings-save-status" role="status">
          {busy ? (
            <Spinner aria-hidden="true" />
          ) : data && !saveError ? (
            <CheckIcon aria-hidden="true" />
          ) : null}
          {t(
            saving
              ? "settingsSaving"
              : resource.pending
                ? "loading"
                : "settingsAutoSave",
          )}
        </span>
      }
    >
      <SettingsResourceState
        resource={resource}
        onRetry={reload}
        placeholder={null}
      />
      {saveError && (
        <RequestFeedback
          title={t("settingsSessionMemorySaveError")}
          description={t("settingsSessionMemoryReconcile")}
          failure={saveError}
          onRetry={reload}
          pending={busy}
          compact
        />
      )}
      <SessionMemoryFields
        data={data}
        busy={busy}
        control={({ field, id, checked, unavailable }) => {
          // Native disabled would drop keyboard focus on the switch that initiated the save.
          const savingHere =
            saving === field &&
            field !== "enabled" &&
            field !== "allowCaptureEvidence";
          return (
            <Switch
              id={id + "-enabled"}
              checked={checked}
              pending={busy && !savingHere}
              aria-disabled={savingHere || undefined}
              onClick={
                savingHere ? (event) => event.preventDefault() : undefined
              }
              className={savingHere ? "cursor-wait" : undefined}
              disabled={unavailable && !checked}
              aria-describedby={id + "-state " + id + "-scope"}
              onCheckedChange={(value) =>
                field === "enableWorkspaceRecovery" && !value
                  ? setConfirm(true)
                  : toggle(field, value)
              }
            />
          );
        }}
      >
        {data &&
          saving !== "enabled" &&
          saving !== "allowCaptureEvidence" &&
          (data.enabled ? (
            <CaptureOverview onSnapshotCheck={reconcileSnapshots} />
          ) : (
            <p>{t("memoryOff")}</p>
          ))}
      </SessionMemoryFields>
      {data && (
        <AppSelect
          label={t("recoveryWindow")}
          disabled={busy}
          value={String(data.workspaceRecoveryHours)}
          options={Array.from({ length: 24 }, (_, i) => ({
            value: String(i + 1),
            label: t("recoveryHours", { hours: i + 1 }),
          }))}
          onChange={(value) =>
            void toggle("workspaceRecoveryHours", Number(value))
          }
        />
      )}
      <AlertDialog open={confirm} onOpenChange={setConfirm}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>{t("stopRecovery")}</AlertDialogTitle>
            <AlertDialogDescription>
              {t("settingsWorkspaceRecoveryScope")}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>{t("cancelRecovery")}</AlertDialogCancel>
            <AlertDialogAction
              onClick={() => void toggle("enableWorkspaceRecovery", false)}
            >
              {t("clearRecovery")}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </SettingsSection>
  );
}
