import { createPortal } from "react-dom";
import { RefreshCw } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { activityTime } from "./activity-time";

/** Keep the snapshot time and reload action aligned across both activity panels. */
export function ActivityRefresh({
  target,
  asOf,
  pending,
  reload,
}: {
  target: HTMLElement | null;
  asOf?: string;
  pending: boolean;
  reload: () => void;
}) {
  const { t, i18n } = useTranslation("activity", { keyPrefix: "capture" });
  if (!target) return null;
  return createPortal(
    <>
      {asOf ? (
        <time dateTime={asOf} title={activityTime(asOf, i18n.language)}>
          {t("updated", {
            time: new Date(asOf).toLocaleTimeString(i18n.language),
          })}
        </time>
      ) : (
        pending && (
          <Skeleton as="span" aria-hidden="true" className="h-3 w-20" />
        )
      )}
      <Button
        type="button"
        size="sm"
        variant="ghost"
        disabled={pending}
        aria-label={t("refresh")}
        aria-busy={pending}
        title={
          asOf
            ? t("updated", { time: activityTime(asOf, i18n.language) })
            : t("refresh")
        }
        onClick={reload}
      >
        <RefreshCw
          aria-hidden="true"
          className={pending ? "motion-safe:animate-spin" : undefined}
        />
        <span>{t("refresh")}</span>
      </Button>
    </>,
    target,
  );
}
