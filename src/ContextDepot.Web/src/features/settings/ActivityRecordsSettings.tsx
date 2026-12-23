import { useEffect, useRef, useState } from "react";
import { CheckIcon, ListChecksIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import {
  Field,
  FieldContent,
  FieldDescription,
  FieldGroup,
  FieldLabel,
} from "@/components/ui/field";
import { Spinner } from "@/components/ui/spinner";
import { Switch } from "@/components/ui/switch";
import { SettingsSection } from "@/pages/settings/SettingsSection";
import { requestFailure, type RequestFailure } from "@/lib/request-failure";
import {
  getActivityRecordsSettings,
  saveActivityRecordsSettings,
  type ActivityCollectionSettings,
  type ActivityRecordsUpdate,
} from "./settings-api";
import { SettingsBodySkeleton } from "./SettingsBodySkeleton";
import { SettingsResourceState } from "./SettingsResourceState";
import { useSettingsResource } from "./use-settings-resource";

/** Controls future activity collection without changing recorded history. */
export function ActivityRecordsSettings() {
  const { t } = useTranslation();
  const resource = useSettingsResource(getActivityRecordsSettings);
  const [saved, setSaved] = useState<ActivityCollectionSettings>();
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState<{
    failure: RequestFailure;
    update: ActivityRecordsUpdate;
  }>();
  const request = useRef<AbortController | null>(null);
  useEffect(() => () => request.current?.abort(), []);

  const data = saved ?? resource.data;
  const busy = saving || resource.pending;
  async function save(update: ActivityRecordsUpdate) {
    if (request.current || !data || busy || resource.error) return;
    const controller = new AbortController();
    request.current = controller;
    setSaving(true);
    try {
      const result = await saveActivityRecordsSettings(
        update,
        controller.signal,
      );
      if (!controller.signal.aborted) {
        // Availability is read afresh when the activity route next mounts.
        setSaved(result);
        setSaveError(undefined);
      }
    } catch (error) {
      if (!controller.signal.aborted)
        setSaveError({ failure: requestFailure(error), update });
    } finally {
      if (!controller.signal.aborted) {
        request.current = null;
        setSaving(false);
      }
    }
  }
  return (
    <SettingsSection
      id="activity-records"
      title={t("activityLog")}
      detail={t("settingsActivityRecordsWhy")}
      icon={ListChecksIcon}
      action={
        (busy || (data && !saveError)) && (
          <span className="settings-save-status" role="status">
            {busy ? (
              <Spinner aria-hidden="true" />
            ) : (
              <CheckIcon aria-hidden="true" />
            )}
            {t(
              saving
                ? "settingsSaving"
                : resource.pending
                  ? "loading"
                  : "settingsAutoSave",
            )}
          </span>
        )
      }
    >
      <SettingsResourceState
        resource={resource}
        onRetry={resource.refresh}
        placeholder={<SettingsBodySkeleton section="activity-records" />}
      />
      {saveError && (
        <RequestFeedback
          title={t("settingsActivityRecordsSaveError")}
          description={
            saveError.failure.retryable
              ? t("settingsActivityRecordsRetry")
              : undefined
          }
          failure={saveError.failure}
          onRetry={() => save(saveError.update)}
          pending={saving}
          compact
        />
      )}
      {data && (
        <FieldGroup aria-busy={busy} className="gap-4">
          <Field orientation="horizontal">
            <FieldLabel htmlFor="activity-records-enabled">
              {t("settingsActivityRecordsEnable")}
            </FieldLabel>
            <Switch
              id="activity-records-enabled"
              aria-describedby="activity-records-description"
              checked={data.collectionEnabled}
              pending={busy}
              disabled={!!resource.error}
              onCheckedChange={(collectionEnabled) =>
                void save({ collectionEnabled })
              }
            />
          </Field>
          <Field orientation="horizontal" className="border-t pt-4">
            <FieldContent>
              <FieldLabel htmlFor="activity-records-knowledge-details">
                {t("settingsActivityRecordsKnowledgeDetails")}
              </FieldLabel>
              <FieldDescription id="activity-records-knowledge-description">
                {t("settingsActivityRecordsKnowledgeWhy")}
              </FieldDescription>
            </FieldContent>
            <Switch
              id="activity-records-knowledge-details"
              aria-describedby="activity-records-knowledge-description"
              checked={data.includeKnowledgeDetails}
              pending={busy}
              disabled={!!resource.error}
              onCheckedChange={(includeKnowledgeDetails) =>
                void save({ includeKnowledgeDetails })
              }
            />
          </Field>
        </FieldGroup>
      )}
    </SettingsSection>
  );
}
