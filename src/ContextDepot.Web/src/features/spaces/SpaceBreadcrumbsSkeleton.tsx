import { ChevronRightIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Skeleton } from "@/components/ui/skeleton";

/** The directory and current-space slots are known even before ancestry arrives. */
export function SpaceBreadcrumbsSkeleton() {
  const { t, ready } = useTranslation(undefined, { useSuspense: false });
  return (
    <section className="space-detail-navigation" aria-hidden="true">
      <ol className="space-breadcrumbs">
        <li className="space-breadcrumb-root">
          <Skeleton as="span" className="space-breadcrumb-root-label">
            <span className="invisible">
              {ready
                ? t("spacesDirectoryLink")
                : "\u00a0\u00a0\u00a0\u00a0\u00a0\u00a0"}
            </span>
          </Skeleton>
          <Skeleton as="span" className="space-breadcrumb-root-short">
            <span className="invisible">
              {ready ? t("spacesTitle") : "\u00a0\u00a0\u00a0\u00a0"}
            </span>
          </Skeleton>
        </li>
        <li>
          <ChevronRightIcon />
          <Skeleton as="span" className="h-3 w-24" />
        </li>
      </ol>
    </section>
  );
}
