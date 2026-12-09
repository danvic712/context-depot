import { ArchiveIcon, FileTextIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { paginationDefaults } from "@/lib/pagination";
import { SpaceActionSkeleton } from "./SpaceActionSkeleton";

/** The archive hint is known even while its documents are loading. */
export function SpaceArchiveNote() {
  const { t, ready } = useTranslation(undefined, { useSuspense: false });
  return (
    <p className="space-archive-note">
      <ArchiveIcon aria-hidden="true" />
      {ready ? (
        t("spacesArchiveHint")
      ) : (
        <Skeleton as="span" className="h-4 w-72 max-w-full" />
      )}
    </p>
  );
}

export function ArchivedDocumentsSkeleton({
  count = paginationDefaults.pageSize,
}: {
  count?: number;
}) {
  return (
    <ul className="archived-document-list" aria-hidden="true" inert>
      {Array.from({ length: count }, (_, index) => (
        <li key={index}>
          <Button asChild variant="ghost" className="archived-document-open">
            <span>
              <FileTextIcon />
              <span className="archived-document-skeleton-copy">
                <strong>
                  {"\u00a0"}
                  <Skeleton as="span" className="h-4 w-3/4" />
                </strong>
                <code>
                  {"\u00a0"}
                  <Skeleton as="span" className="h-3 w-1/2" />
                </code>
                <time>
                  {"\u00a0"}
                  <Skeleton as="span" className="h-3 w-28" />
                </time>
              </span>
            </span>
          </Button>
          <SpaceActionSkeleton
            size="icon"
            variant="ghost"
            className="archived-document-delete"
          />
        </li>
      ))}
    </ul>
  );
}
