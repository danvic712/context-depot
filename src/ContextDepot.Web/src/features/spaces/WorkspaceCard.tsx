import { ChevronRightIcon, FolderIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Link, useLocation } from "react-router";
import { Skeleton } from "@/components/ui/skeleton";
import { type WorkspaceSummary } from "@/features/spaces/workspace-summary";
import "@/styles/workspace-card.css";

type Workspace = Pick<
  WorkspaceSummary,
  "id" | "name" | "description" | "path" | "contextCount" | "documentCount"
>;

export function WorkspaceCounts({
  space,
  hideEmpty = false,
}: {
  space: Pick<Workspace, "contextCount" | "documentCount">;
  hideEmpty?: boolean;
}) {
  const { t, i18n } = useTranslation();
  if (hideEmpty && space.contextCount === 0 && space.documentCount === 0)
    return null;
  const number = new Intl.NumberFormat(i18n.resolvedLanguage);
  return (
    <div className="space-counts" title={t("spaceCountsHint")}>
      {(!hideEmpty || space.contextCount > 0) && (
        <span>
          {t("spacesContextCount", {
            count: space.contextCount,
            value: number.format(space.contextCount),
          })}
        </span>
      )}
      {(!hideEmpty || space.documentCount > 0) && (
        <span>
          {t("spacesDocumentCount", {
            count: space.documentCount,
            value: number.format(space.documentCount),
          })}
        </span>
      )}
    </div>
  );
}

export function WorkspaceCard({
  space,
  navigation,
}: {
  space: Workspace;
  navigation: "home" | "spaces";
}) {
  const { t } = useTranslation();
  const location = useLocation();
  return (
    <Link
      className="space-card"
      to={`/spaces/${space.id}`}
      state={{
        from: location.pathname + location.search,
        navigation,
        focusSpace: true,
      }}
    >
      <div className="space-card-top">
        <span className="space-card-icon">
          <FolderIcon aria-hidden="true" />
        </span>
      </div>
      <h3 title={space.name}>{space.name}</h3>
      <p
        className="space-card-description"
        title={space.description ?? undefined}
      >
        {space.description || t("spaceNoDescription")}
      </p>
      <div className="space-card-footer">
        <span className="space-card-path" title={space.path}>
          {space.path}
        </span>
        <WorkspaceCounts space={space} />
        <ChevronRightIcon className="space-card-arrow" aria-hidden="true" />
      </div>
    </Link>
  );
}

/** Reserves the desktop and compact home card slots, including the create tile. */
export function WorkspaceCardSkeleton({
  create = false,
}: {
  create?: boolean;
}) {
  return (
    <article
      className={`space-card space-card-skeleton${create ? " space-create-card" : ""}`}
      aria-hidden="true"
    >
      {create ? (
        <Skeleton as="span" className="space-card-icon" />
      ) : (
        <span className="space-card-top">
          <Skeleton as="span" className="space-card-icon" />
        </span>
      )}
      {create ? (
        <strong>
          <Skeleton as="span" className="block h-5 w-24" />
        </strong>
      ) : (
        <h3>
          <Skeleton as="span" className="block h-5 w-2/3" />
        </h3>
      )}
      <p className="space-card-description">
        <Skeleton as="span" className="block h-4 w-full" />
      </p>
      <footer
        className={`space-card-footer${create ? " space-create-footer" : ""}`}
      >
        <Skeleton as="span" className="h-3 w-1/2" />
        {!create && (
          <>
            <span className="space-counts">
              <Skeleton as="span" className="h-3 w-12" />
            </span>
            <ChevronRightIcon className="space-card-arrow" aria-hidden="true" />
          </>
        )}
      </footer>
    </article>
  );
}
