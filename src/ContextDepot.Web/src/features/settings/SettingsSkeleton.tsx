import { useTranslation } from "react-i18next";
import { ChevronRightIcon } from "lucide-react";
import { PageHeaderSkeleton } from "@/components/content/PageHeader";
import { Skeleton } from "@/components/ui/skeleton";
import { SettingsSection } from "@/pages/settings/SettingsSection";
import { SettingsAppearance } from "./SettingsAppearance";
import {
  SettingsBodySkeleton,
  SettingsSwitchSkeleton,
} from "./SettingsBodySkeleton";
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
  const { t, ready } = useTranslation(undefined, { useSuspense: false });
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
                  <>
                    <div className="settings-session-memory-toggle">
                      <section>
                        <div className="settings-session-memory-label">
                          <span className="settings-placeholder-text">
                            {t("settingsSessionMemoryEnable")}
                          </span>
                          <span className="settings-session-memory-state settings-placeholder-text">
                            {t("settingsSessionMemoryUnknown")}
                          </span>
                        </div>
                        <p className="settings-session-memory-scope">
                          <span className="settings-placeholder-text">
                            {t("settingsSessionMemoryScope")}
                          </span>
                        </p>
                      </section>
                      <SettingsSwitchSkeleton />
                    </div>
                    <div className="settings-session-memory-guidance">
                      <section>
                        <h3>
                          <span className="settings-placeholder-text">
                            {t("settingsSessionMemoryDisabledTitle")}
                          </span>
                        </h3>
                        <p>
                          <span className="settings-placeholder-text">
                            {t("settingsSessionMemoryDisabledWhy")}
                          </span>
                        </p>
                      </section>
                      <section>
                        <h3>
                          <span className="settings-placeholder-text">
                            {t("settingsSessionMemoryRequirementsTitle")}
                          </span>
                        </h3>
                        <p>
                          <span className="settings-placeholder-text">
                            {t("settingsSessionMemoryRequirements")}
                          </span>
                        </p>
                        <span className="settings-text-link settings-session-memory-link">
                          <span className="settings-placeholder-text">
                            {t("settingsSessionMemoryInference")}
                          </span>
                          <ChevronRightIcon aria-hidden="true" />
                        </span>
                      </section>
                    </div>
                  </>
                ) : id === "connections" ? (
                  <section className="settings-connections-grid">
                    <section>
                      <Skeleton className="h-4 w-24" />
                      <Skeleton className="mt-2 h-10 w-full" />
                      <Skeleton className="mt-2 h-4 w-4/5" />
                    </section>
                    <Skeleton className="h-9 w-20" />
                    <Skeleton className="h-5 w-44" />
                  </section>
                ) : id === "about" ? (
                  <>
                    <section className="settings-about-details">
                      <Skeleton className="h-4 w-24" />
                      <Skeleton className="h-4 w-20" />
                    </section>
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
