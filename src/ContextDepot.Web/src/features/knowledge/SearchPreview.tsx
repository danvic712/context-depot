import {
  Collapsible,
  CollapsibleTrigger,
  CollapsibleContent,
} from "@/components/ui/collapsible";
import { contextReviewsPath } from "@/features/reviews/review-filters";
import { Report } from "@/features/reviews/Discovery";
import { KnowledgeCopyButton } from "./KnowledgeCopyButton";
import { useCallback, useState, type RefObject } from "react";
import { reviews, useReviewText } from "@/features/reviews/api";
import { useRequestResource } from "@/hooks/use-request-resource";
import { Link, useLocation } from "react-router";
import { LayersIcon } from "lucide-react";
import { knowledgePath } from "./knowledge-routes";
import { useTranslation } from "react-i18next";
import { ArrowLeftIcon } from "lucide-react";
import { Alert, AlertDescription, AlertAction } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import type { Resource } from "@/hooks/use-request-resource";
import type { SearchHit, SearchWorkspace } from "./search-api";
import { type KnowledgePreview } from "@/features/knowledge/knowledge-models";
import { SearchEmpty, SearchPreviewContent } from "./SearchContent";
import { SearchPreviewSkeleton } from "./SearchSkeleton";

export function SearchPreview({
  item,
  resource,
  workspace,
  searchPending = false,
  onBack,
  onRetry,
  paneRef,
}: {
  item?: SearchHit;
  resource: Resource<KnowledgePreview>;
  workspace?: SearchWorkspace;
  searchPending?: boolean;
  onBack: () => void;
  onRetry: () => void;
  paneRef: RefObject<HTMLElement | null>;
}) {
  const { t } = useTranslation();
  const location = useLocation();
  const reviewText = useReviewText();
  const [attempt, retry] = useState(0);
  const selected =
    !searchPending &&
    !resource.pending &&
    !resource.error &&
    item?.type === "context" &&
    resource.data?.type === "context" &&
    resource.data.id === item.id
      ? item.id
      : undefined;
  const loadSummary = useCallback(
    (signal: AbortSignal) => reviews.summary(signal, selected),
    [selected],
  );
  const summary = useRequestResource(
    JSON.stringify([selected, location.search]),
    attempt,
    selected ? loadSummary : null,
  );
  const count =
    summary.error || summary.pending ? 0 : (summary.data?.openCount ?? 0);
  const searchReturn = location.pathname + location.search;
  return (
    <section
      className="search-preview-pane"
      aria-labelledby="search-preview-title"
      aria-busy={resource.pending || searchPending}
      tabIndex={-1}
      ref={paneRef}
    >
      <div className="search-pane-toolbar">
        <div className="search-reader-navigation">
          <Button
            className="search-return"
            variant="ghost"
            size="sm"
            aria-label={t("searchBackToList")}
            onClick={onBack}
          >
            <ArrowLeftIcon data-icon="inline-start" aria-hidden="true" />
            <span className="search-return-label">{t("searchBackToList")}</span>
          </Button>
          <h2 id="search-preview-title">{t("searchReaderTitle")}</h2>
        </div>
        <div className="search-preview-actions">
          {!searchPending &&
            item?.id === resource.data?.id &&
            !resource.error &&
            !resource.pending &&
            resource.data?.type === "context" && (
              <Report
                searchReturn={searchReturn}
                recordTitle={resource.data.title}
                relatedCount={count}
                key={resource.data.id}
                id={resource.data.id}
                workspace={resource.data.workspace}
              />
            )}
          <KnowledgeCopyButton
            detail={resource.error ? undefined : resource.data}
            pending={resource.pending || searchPending}
          />
          {workspace &&
            resource.data &&
            !resource.error &&
            !resource.pending &&
            !searchPending &&
            workspace.path === resource.data.workspace && (
              <Button asChild variant="outline" size="sm">
                <Link
                  to={knowledgePath(
                    resource.data.type,
                    resource.data.id,
                    workspace.id,
                  )}
                  state={{
                    from: location.pathname + location.search,
                    navigation: "spaces",
                    openContextId:
                      resource.data.type === "context"
                        ? resource.data.id
                        : undefined,
                  }}
                >
                  <LayersIcon data-icon="inline-start" aria-hidden="true" />
                  {t("searchViewInSpace")}
                </Link>
              </Button>
            )}
        </div>
      </div>
      <div
        className="search-preview-scroll"
        key={item ? `${item.type}:${item.id}` : "empty"}
      >
        {!item && searchPending ? (
          <SearchPreviewSkeleton />
        ) : !item ? (
          <SearchEmpty
            title={t("dialogSelect")}
            description={t("dialogSelectWhy")}
          />
        ) : resource.error ? (
          <RequestFeedback
            title={t("dialogPreviewError")}
            description={t("dialogPreviewErrorWhy")}
            failure={resource.error}
            pending={resource.pending}
            onRetry={onRetry}
            recoveryAction={{ label: t("searchBackToList"), onClick: onBack }}
          />
        ) : !resource.data ? (
          <SearchPreviewSkeleton />
        ) : (
          <article
            key={`${resource.data.type}:${resource.data.id}`}
            className="search-preview-document"
          >
            <SearchPreviewContent
              detail={resource.data}
              workspaceName={
                workspace?.name ??
                resource.data.workspaceName ??
                t("searchUnknownSpace")
              }
            />
            {!searchPending &&
              !resource.pending &&
              item.id === resource.data.id &&
              item.type === resource.data.type &&
              !!item.matchReasons?.length &&
              ((item.type === "context"
                ? resource.data.content === item.excerpt
                : !!item.contentHash &&
                  item.contentHash === resource.data.contentHash &&
                  resource.data.content.includes(item.excerpt)) &&
              item.workspace === resource.data.workspace &&
              item.title === resource.data.title ? (
                <Collapsible className="memory-reasons">
                  <CollapsibleTrigger asChild>
                    <Button variant="ghost">{t("memoryWhy")}</Button>
                  </CollapsibleTrigger>
                  <CollapsibleContent>
                    <p>
                      {t("memoryScope")} ·{" "}
                      {new URLSearchParams(location.search).get("workspace") ||
                        t("allSpaces")}
                    </p>
                    <ul>
                      {item.matchReasons.map(({ kind, text }) => (
                        <li key={kind}>
                          {t(`memory_${kind}` as const)}
                          {text && item.excerpt.includes(text)
                            ? " · " + text
                            : null}
                        </li>
                      ))}
                    </ul>
                  </CollapsibleContent>
                </Collapsible>
              ) : (
                <p>{t("memoryStale")}</p>
              ))}
            {selected && summary.error && (
              <RequestFeedback
                title={reviewText("related")}
                failure={summary.error}
                onRetry={() => retry((n) => n + 1)}
                pending={summary.pending}
                compact
              />
            )}
            {selected && count > 0 && (
              <Alert
                role="status"
                variant="soft-warning"
                className="mt-4 flex flex-wrap items-center justify-between gap-2"
              >
                <AlertDescription className="min-w-0 flex-1 basis-48">
                  {reviewText("pendingSearch", { count })}
                </AlertDescription>
                <AlertAction>
                  <Button variant="link" asChild className="min-h-11 px-0">
                    <Link
                      to={contextReviewsPath(selected)}
                      state={{ searchReturn }}
                    >
                      {reviewText("viewPending")}
                    </Link>
                  </Button>
                </AlertAction>
              </Alert>
            )}
          </article>
        )}
      </div>
    </section>
  );
}
