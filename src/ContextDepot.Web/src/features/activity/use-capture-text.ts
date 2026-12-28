import { useTranslation } from "react-i18next";
import { activityTime } from "./activity-time";
import type messages from "../../../../../locales/en-US/activity-log.json";
/** Translate fixed wire codes with a safe fallback for newer backends. */
export function useCaptureText() {
  const { t, i18n } = useTranslation("activity", { keyPrefix: "capture" });
  function label(value: string) {
    return i18n.exists("capture." + value, { ns: "activity" })
      ? t(value as keyof typeof messages.activity.capture)
      : t("unknown");
  }
  return {
    t,
    label,
    language: i18n.language,
    time: (value: string) => activityTime(value, i18n.language),
  };
}
