import { useTranslation } from "react-i18next";
import { StatusBadge } from "@/components/feedback/StatusBadge";
import type { ActivityOutcome } from "./activity-query";

/** Localized outcome, conveyed in text as well as by its status tone. */
export function CallOutcomeBadge({ outcome }: { outcome: ActivityOutcome }) {
  const { t } = useTranslation("activity");
  return (
    <StatusBadge
      tone={
        outcome === "succeeded"
          ? "success"
          : outcome === "failed"
            ? "danger"
            : "neutral"
      }
    >
      {t(`calls.outcomes.${outcome}`)}
    </StatusBadge>
  );
}
