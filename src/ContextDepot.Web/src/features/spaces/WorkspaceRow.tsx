import { useId } from "react";
import { Badge } from "@/components/ui/badge";
import {
  ArrowRightIcon,
  ChevronRightIcon,
  FolderIcon,
  FolderOpenIcon,
} from "lucide-react";
import { useTranslation } from "react-i18next";
import { useReviewSummary } from "@/features/reviews/summary-context";
import { useReviewText } from "@/features/reviews/api";
import { Link, useLocation } from "react-router";
import { Skeleton } from "@/components/ui/skeleton";
import type { Space } from "./spaces-api";
import {
  DirectoryParameter,
  directoryScrollStorageKey,
} from "./directory-enums";
import {
  workspaceDetailTarget,
  workspaceDirectoryParams,
} from "./directory-query";

export function WorkspaceRow({
  space,
  directoryPage,
  showPath = false,
  expanded = false,
}: {
  space: Space;
  directoryPage?: number;
  showPath?: boolean;
  expanded?: boolean;
}) {
  const { t, i18n } = useTranslation();
  const location = useLocation();
  const params = new URLSearchParams(location.search);
  const directory = workspaceDirectoryParams(
    params,
    location.pathname !== "/spaces",
  );
  if (directoryPage && directoryPage > 1)
    directory.set(DirectoryParameter.Page, String(directoryPage));
  const review = useReviewText();
  const pending = useReviewSummary().summary?.workspaces.find(
    (w) => w.workspaceId === space.id,
  )?.openCount;
  const locale = i18n.resolvedLanguage;
  const contentCount = space.contextCount + space.documentCount;
  const number = new Intl.NumberFormat(locale);
  const subtitle = showPath ? space.path : space.description || space.path;
  const descriptionId = useId();
  const reviewLabel = review("spacePending", {
    name: space.name,
    count: pending ?? 0,
  });
  const reviewBadge = pending ? (
    <Badge variant="secondary" asChild>
      <Link
        className="review-space"
        to={"/reviews?workspaceId=" + space.id}
        aria-label={reviewLabel}
        title={reviewLabel}
      >
        {review("spaceBadge", {
          value: pending > 99 ? "99+" : number.format(pending),
        })}
        <ArrowRightIcon aria-hidden="true" />
      </Link>
    </Badge>
  ) : null;
  const WorkspaceIcon = expanded ? FolderOpenIcon : FolderIcon;
  return (
    <section className="workspace-row">
      <span className="workspace-row-icon" aria-hidden="true">
        <WorkspaceIcon />
      </span>
      <div className="workspace-row-identity">
        <div className="workspace-row-title">
          <h3 title={space.name}>
            <Link
              className="workspace-row-link"
              aria-describedby={
                descriptionId + " " + descriptionId + "-summary"
              }
              to={workspaceDetailTarget(space.id, directory)}
              onClick={(event) => {
                if (location.pathname !== "/spaces") return;
                try {
                  sessionStorage.setItem(
                    directoryScrollStorageKey,
                    JSON.stringify({
                      url: `/spaces${directory.size ? `?${directory}` : ""}`,
                      top: window.scrollY,
                      listTop:
                        event.currentTarget.closest(".workspace-list-panel")
                          ?.scrollTop ?? 0,
                    }),
                  );
                } catch {
                  /* Browsing remains available when storage is blocked. */
                }
              }}
              state={{
                from: location.pathname + location.search,
                navigation: "spaces",
                focusSpace: true,
              }}
            >
              {space.name}
            </Link>
          </h3>
          {reviewBadge}
        </div>
        <p
          id={descriptionId}
          title={subtitle}
          data-identifier={showPath || !space.description || undefined}
        >
          {subtitle}
        </p>
      </div>
      <span
        className="workspace-row-summary"
        data-empty={
          (contentCount === 0 && space.subspaceCount === 0) || undefined
        }
      >
        <span id={descriptionId + "-summary"} className="workspace-row-counts">
          {contentCount > 0
            ? t("spacesKnowledgeCount", {
                count: contentCount,
                value: number.format(contentCount),
              })
            : space.subspaceCount === 0 && t("spacesFilterEmpty")}
          {space.subspaceCount > 0 && (
            <span className="workspace-row-child-count">
              {t("spacesChildCount", {
                count: space.subspaceCount,
                value: number.format(space.subspaceCount),
              })}
            </span>
          )}
        </span>
        {reviewBadge}
      </span>
      <ChevronRightIcon className="workspace-row-arrow" aria-hidden="true" />
    </section>
  );
}

export function WorkspaceRowSkeleton() {
  return (
    <div className="workspace-row workspace-row-skeleton" aria-hidden="true">
      <Skeleton className="workspace-row-icon" />
      <div className="workspace-row-identity">
        <div className="workspace-row-title">
          <Skeleton className="workspace-title-skeleton" />
        </div>
        <Skeleton className="workspace-description-skeleton" />
      </div>
      <Skeleton className="workspace-row-summary workspace-summary-skeleton" />
      <Skeleton className="workspace-row-arrow" />
    </div>
  );
}
