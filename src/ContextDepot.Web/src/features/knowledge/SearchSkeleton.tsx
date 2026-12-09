import { useTranslation } from "react-i18next";
import { PageHeaderSkeleton } from "@/components/content/PageHeader";
import {
  Field,
  FieldDescription,
  FieldGroup,
  FieldTitle,
} from "@/components/ui/field";
import { Separator } from "@/components/ui/separator";
import { Skeleton } from "@/components/ui/skeleton";
import { activeSearchFilters } from "./search-filter-state";
import { SearchResultsSkeleton } from "./SearchResultSkeletons";
import "@/styles/markdown-body.css";
import "@/styles/search-box.css";
import "@/styles/search.css";

export function SearchPreviewSkeleton() {
  return (
    <article
      className="search-preview-document search-preview-skeleton"
      aria-hidden="true"
    >
      <header className="knowledge-heading search-preview-heading">
        <Skeleton className="h-[1.375rem] w-16" />
        <div className="search-preview-title-skeleton">
          <Skeleton className="h-full w-4/5" />
        </div>
        <Skeleton className="h-5 w-2/3" />
      </header>
      <div className="markdown-body search-skeleton-lines">
        <Skeleton className="mb-3 h-6 w-1/2" />
        <Skeleton className="h-3 w-full" />
        <Skeleton className="h-3 w-full" />
        <Skeleton className="h-3 w-3/4" />
        <Skeleton className="mt-4 h-3 w-full" />
        <Skeleton className="h-3 w-4/5" />
        <Skeleton className="mt-4 h-24 w-full" />
      </div>
    </article>
  );
}

export function SearchWorkspaceSkeleton({ label }: { label?: string }) {
  return (
    <div
      className="search-workspace-loading"
      role={label ? "status" : undefined}
      aria-label={label}
    >
      <Skeleton className="h-8 w-full" />
      <Skeleton className="h-8 w-4/5" />
    </div>
  );
}

function SearchFilterSkeleton({ params }: { params: URLSearchParams }) {
  const activeCount = activeSearchFilters(params);
  const documents = params.get("type") === "documents";
  return (
    <aside className="search-controls-pane">
      <div className="search-filter-heading">
        <div className="search-filter-title">
          <Skeleton className="h-4 w-24" />
          {activeCount > 0 && (
            <Skeleton className="h-[1.375rem] w-6 rounded-full" />
          )}
        </div>
        <Skeleton
          data-slot="button"
          className={`search-filter-trigger h-9 ${activeCount ? "w-36" : "w-28"}`}
        />
        <Skeleton data-slot="button" className="h-8 w-20" />
      </div>
      <div className="search-controls-scroll">
        <div className="search-box" data-sidebar>
          <FieldGroup>
            <Field>
              <FieldTitle>
                <Skeleton className="h-[1lh] w-20" />
              </FieldTitle>
              <div className="search-input-group search-input-skeleton">
                <Skeleton className="size-4 shrink-0" />
                <Skeleton className="h-4 w-1/2" />
              </div>
              <Skeleton
                data-slot="button"
                className="search-sidebar-submit min-w-20"
              />
            </Field>
          </FieldGroup>
        </div>
        <div className="search-filter-content">
          <FieldGroup className="search-filters">
            <Field className="search-type-field">
              <FieldTitle>
                <Skeleton className="h-[1lh] w-20" />
              </FieldTitle>
              <div data-slot="toggle-group" className="gap-px">
                {[0, 1, 2].map((index) => (
                  <Skeleton key={index} data-slot="toggle-group-item" />
                ))}
              </div>
            </Field>
            <Field
              className="search-kind-field"
              data-disabled={documents || undefined}
            >
              <FieldTitle>
                <Skeleton className="h-[1lh] w-20" />
              </FieldTitle>
              <Skeleton data-slot="select-trigger" />
              {documents && (
                <FieldDescription>
                  <Skeleton
                    as="span"
                    className="inline-block h-[1lh] w-4/5 align-top"
                  />
                </FieldDescription>
              )}
            </Field>
            <Separator />
            <Field className="search-workspace-field">
              <FieldTitle>
                <Skeleton className="h-[1lh] w-20" />
              </FieldTitle>
              <div
                data-slot="toggle-group"
                className="search-workspace-options gap-1"
              >
                <Skeleton data-slot="toggle-group-item" />
                {!!params.get("workspace") && (
                  <Skeleton data-slot="toggle-group-item" />
                )}
              </div>
              <SearchWorkspaceSkeleton />
            </Field>
          </FieldGroup>
        </div>
      </div>
    </aside>
  );
}

export function SearchPageSkeleton({
  // The startup shell can render before the router is mounted.
  search = typeof window === "undefined" ? "" : window.location.search,
}: { search?: string } = {}) {
  const { t, ready } = useTranslation(undefined, { useSuspense: false });
  const params = new URLSearchParams(search);
  const recent = !params.get("q")?.trim();
  return (
    <div
      className="search-workbench search-page-skeleton"
      data-reading={params.get("read") === "1" || undefined}
      aria-hidden="true"
    >
      <PageHeaderSkeleton
        title={ready ? t("searchTitle") : undefined}
        description={ready ? t("searchSub") : undefined}
      />
      <div className="search-panes">
        <SearchFilterSkeleton params={params} />
        <section
          className="search-results-pane"
          data-recent={recent || undefined}
        >
          <div className="search-pane-toolbar">
            <Skeleton className="h-5 w-24" />
            <Skeleton className="h-3 w-16" />
          </div>
          <div className="search-results-scroll">
            <SearchResultsSkeleton recent={recent} />
          </div>
        </section>
        <section className="search-preview-pane">
          <div className="search-pane-toolbar">
            <div className="search-reader-navigation">
              <Skeleton className="search-return h-8 w-24" />
              <Skeleton className="h-5 w-16" />
            </div>
            <div className="search-preview-actions">
              <span
                data-slot="button"
                className="inline-flex h-8 items-center gap-1.5 px-2.5"
              >
                <Skeleton as="span" className="size-4" />
                <Skeleton as="span" className="knowledge-copy-label h-4 w-12" />
              </span>
            </div>
          </div>
          <div className="search-preview-scroll">
            <SearchPreviewSkeleton />
          </div>
        </section>
      </div>
    </div>
  );
}
