import { CheckIcon, MonitorIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Field, FieldGroup, FieldLabel } from "@/components/ui/field";
import { Spinner } from "@/components/ui/spinner";
import { SettingsSection } from "@/pages/settings/SettingsSection";
import type { Lang } from "@/lib/i18n";
import type { Theme } from "./browser-preferences";
import { ThemeOptions } from "./ThemeOptions";
import { LanguageOptions } from "./LanguageOptions";

/** Reserves the same appearance control slots before preferences are available. */
export function SettingsAppearance({
  preferences,
}: {
  preferences?: {
    theme: Theme;
    language: Lang;
    pending: boolean;
    onTheme: (theme: Theme) => void;
    onLanguage: (language: Lang) => void;
  };
}) {
  const { t } = useTranslation(undefined, { useSuspense: false });
  return (
    <SettingsSection
      id="appearance"
      title={t("appearance")}
      detail={t("appearanceWhy")}
      placeholder={!preferences}
      icon={MonitorIcon}
      action={
        <span
          className="settings-save-status"
          role={preferences ? "status" : undefined}
        >
          {preferences?.pending ? (
            <Spinner aria-hidden="true" />
          ) : (
            <CheckIcon aria-hidden="true" />
          )}
          {preferences ? (
            t(preferences.pending ? "settingsSaving" : "settingsAutoSave")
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
            {preferences ? (
              t("theme")
            ) : (
              <span className="settings-placeholder-text">{t("theme")}</span>
            )}
          </FieldLabel>
          <ThemeOptions
            value={preferences?.theme}
            pending={preferences?.pending ?? false}
            onChange={preferences?.onTheme}
          />
        </Field>
        <Field className="settings-language-field">
          <FieldLabel>
            {preferences ? (
              t("language")
            ) : (
              <span className="settings-placeholder-text">{t("language")}</span>
            )}
          </FieldLabel>
          <LanguageOptions
            value={preferences?.language}
            onChange={preferences?.onLanguage}
            pending={preferences?.pending ?? false}
          />
        </Field>
      </FieldGroup>
    </SettingsSection>
  );
}
