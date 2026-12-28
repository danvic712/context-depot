import { useTranslation } from "react-i18next";
import {
  StatusBadge,
  type StatusTone,
} from "@/components/feedback/StatusBadge";

const states = {
  draft: "setupDraftState",
  unknown: "settingsState_unknown",
  available: "settingsState_available",
  unavailable: "settingsState_unavailable",
  active: "settingsState_active",
  revoked: "settingsState_revoked",
  configured: "settingsState_configured",
  unconfigured: "settingsState_unconfigured",
  degraded: "settingsState_degraded",
  complete: "settingsState_complete",
  repairing: "settingsState_repairing",
  pending: "settingsState_pending",
} as const;
const tones: Record<string, StatusTone> = {
  draft: "neutral",
  available: "success",
  active: "success",
  complete: "success",
  configured: "neutral",
  unavailable: "danger",
  revoked: "neutral",
  unconfigured: "warning",
  degraded: "warning",
  pending: "warning",
  repairing: "warning",
  unknown: "neutral",
};
export function SettingsStatus({ state }: { state: string }) {
  const { t } = useTranslation();
  return (
    <StatusBadge tone={tones[state] ?? "neutral"}>
      {t(states[state as keyof typeof states] ?? states.unknown)}
    </StatusBadge>
  );
}
