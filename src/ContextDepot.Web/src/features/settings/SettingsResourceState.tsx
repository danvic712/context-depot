import { useTranslation } from "react-i18next";
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import type { ReactNode } from "react";
import { Skeleton } from "@/components/ui/skeleton";
import type { Resource } from "@/hooks/use-request-resource";

export function SettingsResourceState<T>({
  resource,
  onRetry,
  placeholder,
}: {
  resource: Resource<T>;
  onRetry: () => void;
  /** Pass null when the content already reserves its own loading slots. */
  placeholder?: ReactNode;
}) {
  const { t } = useTranslation();
  return (
    <>
      {resource.error && (
        <RequestFeedback
          title={t("settingsLoadError")}
          failure={resource.error}
          onRetry={onRetry}
          pending={resource.pending}
          stale={!!resource.data}
          compact
        />
      )}
      {!resource.data && resource.pending && !resource.error && (
        <section
          role="status"
          aria-label={t("loading")}
          className={
            placeholder === null
              ? "settings-loading sr-only"
              : "settings-loading"
          }
        >
          {placeholder === undefined ? (
            <span className="settings-generic-loading" aria-hidden="true">
              <Skeleton as="span" className="h-5 w-1/3" />
              <Skeleton as="span" className="h-12 w-full" />
              <Skeleton as="span" className="h-5 w-2/3" />
            </span>
          ) : (
            placeholder
          )}
        </section>
      )}
    </>
  );
}
