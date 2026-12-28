import { LayoutGroup } from "@/components/layout/LayoutGroup";
import { useLoadingLabels } from "@/hooks/use-loading-labels";
import { SessionMemoryFields } from "./SessionMemoryFields";
import { PageHeaderSkeleton } from "@/components/content/PageHeader";
import { Skeleton } from "@/components/ui/skeleton";
import { SettingsSection } from "@/pages/settings/SettingsSection";
import { SettingsAppearance } from "./SettingsAppearance";
import { SettingsBodySkeleton } from "./SettingsBodySkeleton";
import { SettingsLayout } from "./SettingsLayout";
import { settingsSections } from "./settings-sections";
import { SettingsRetrieval, SettingsStorage } from "./SettingsOverviewSections";

const details = {
  inference: "settingsInferenceWhy",
  "session-memory": "settingsSessionMemoryWhy",
  "activity-records": "settingsActivityRecordsWhy",
  telemetry: "settingsTelemetryWhy",
  "access-keys": "settingsKeysWhy",
  connections: "connectionsWhy",
  about: "aboutWhy",
} as const;

/** Uses the same card, navigation and responsive layout as the settings route. */
export function SettingsSkeleton() {
  const { t, ready } = useLoadingLabels();
  return (
    <SettingsLayout
      heading={
        <PageHeaderSkeleton
          title={ready ? t("settingsTitle") : undefined}
          description={ready ? t("settingsSub") : undefined}
        />
      }
    >
      {settingsSections.map(([id, title, Icon]) => {
        switch (id) {
          case "appearance":
            return <SettingsAppearance key={id} />;
          case "storage":
            return <SettingsStorage key={id} placeholder />;
          case "retrieval":
            return <SettingsRetrieval key={id} placeholder />;
          default:
            return (
              <SettingsSection
                key={id}
                id={id}
                title={
                  id === "about"
                    ? "ContextDepot"
                    : t(
                        id === "inference"
                          ? "settingsInferenceTitle"
                          : id === "access-keys"
                            ? "settingsKeysTitle"
                            : title,
                      )
                }
                detail={t(details[id])}
                icon={Icon}
                placeholder
                action={
                  id === "inference" || id === "access-keys" ? (
                    <Skeleton as="span" className="block h-9 w-28" />
                  ) : id === "session-memory" ? (
                    <span className="settings-save-status">
                      <span className="settings-placeholder-text">
                        {t("settingsAutoSave")}
                      </span>
                    </span>
                  ) : undefined
                }
              >
                {id === "session-memory" ? (
                  <SessionMemoryFields placeholder />
                ) : id === "connections" ? (
                  <LayoutGroup className="settings-connections-grid">
                    <LayoutGroup>
                      <Skeleton className="h-4 w-24" />
                      <Skeleton className="mt-2 h-10 w-full" />
                      <Skeleton className="mt-2 h-4 w-4/5" />
                    </LayoutGroup>
                    <Skeleton className="h-9 w-20" />
                    <Skeleton className="h-5 w-44" />
                  </LayoutGroup>
                ) : id === "about" ? (
                  <>
                    <LayoutGroup className="settings-about-details">
                      <Skeleton className="h-4 w-24" />
                      <Skeleton className="h-4 w-20" />
                    </LayoutGroup>
                    <Skeleton className="mt-3 h-5 w-40" />
                  </>
                ) : (
                  <SettingsBodySkeleton section={id} />
                )}
              </SettingsSection>
            );
        }
      })}
    </SettingsLayout>
  );
}
