import { CheckIcon, MonitorIcon } from "lucide-react";
import { useLoadingLabels } from "@/hooks/use-loading-labels";
import { Field, FieldGroup, FieldLabel } from "@/components/ui/field";
import { Spinner } from "@/components/ui/spinner";
import { SettingsSection } from "@/pages/settings/SettingsSection";
import type { ReactNode } from "react";
import { ThemePreview } from "./ThemePreview";
import { themeOptions } from "./theme-options";

/** Omit controls during startup. Only the loaded settings route imports the interactive choosers. */
export function SettingsAppearance({
  controls,
}: {
  controls?: {
    theme: ReactNode;
    language: ReactNode;
    pending: boolean;
  };
}) {
  const { t } = useLoadingLabels();
  return (
    <SettingsSection
      id="appearance"
      title={t("appearance")}
      detail={t("appearanceWhy")}
      placeholder={!controls}
      icon={MonitorIcon}
      action={
        <span
          className="settings-save-status"
          role={controls ? "status" : undefined}
        >
          {controls?.pending ? (
            <Spinner aria-hidden="true" />
          ) : (
            <CheckIcon aria-hidden="true" />
          )}
          {controls ? (
            t(controls.pending ? "settingsSaving" : "settingsAutoSave")
          ) : (
            <span className="settings-placeholder-text">
              {t("settingsAutoSave")}
            </span>
          )}
        </span>
      }
    >
      <FieldGroup className="settings-appearance-grid">
        <Field>
          <FieldLabel>
            {controls ? (
              t("theme")
            ) : (
              <span className="settings-placeholder-text">{t("theme")}</span>
            )}
          </FieldLabel>
          {controls ? (
            controls.theme
          ) : (
            <span className="settings-theme-options" data-slot="toggle-group">
              {themeOptions.map((option) => (
                <span
                  key={option.value}
                  data-slot="toggle-group-item"
                  className="items-center justify-center opacity-50"
                >
                  <ThemePreview option={option} label={t(option.value)} />
                </span>
              ))}
            </span>
          )}
        </Field>
        <Field className="settings-language-field">
          <FieldLabel>
            {controls ? (
              t("language")
            ) : (
              <span className="settings-placeholder-text">{t("language")}</span>
            )}
          </FieldLabel>
          {controls ? (
            controls.language
          ) : (
            <span
              className="settings-language-options flex"
              data-slot="toggle-group"
            >
              <span data-slot="toggle-group-item" />
              <span data-slot="toggle-group-item" />
            </span>
          )}
        </Field>
      </FieldGroup>
    </SettingsSection>
  );
}
