import { PageHeaderSkeleton } from "@/components/content/PageHeader";
import { Skeleton } from "@/components/ui/skeleton";
import { SheetFooter, SheetHeader } from "@/components/ui/sheet";
import { Separator } from "@/components/ui/separator";
import "@/styles/markdown-body.css";
import "@/styles/knowledge-reader.css";

export function KnowledgeReaderTitleSkeleton() {
  return (
    <span className="reader-panel-title-skeleton" aria-hidden="true">
      <Skeleton as="span" className="reader-title-line" />
      <Skeleton as="span" className="reader-title-line" />
    </span>
  );
}

export function KnowledgeReaderMetadataSkeleton() {
  return (
    <div className="reader-metadata-skeleton" aria-hidden="true">
      <Skeleton className="h-5 w-16" />
      <Skeleton className="h-3 w-32" />
    </div>
  );
}

export function KnowledgeContentSkeleton({
  showHeading = true,
  document = false,
}: {
  showHeading?: boolean;
  document?: boolean;
}) {
  return (
    <div className="knowledge-content-skeleton" aria-hidden="true">
      {showHeading && (
        <div className="reader-heading-skeleton">
          <Skeleton className="h-5 w-16" />
          <Skeleton className="reader-title-skeleton" />
          <Skeleton className="h-4 w-2/3" />
        </div>
      )}
      <div
        className={
          showHeading
            ? "reader-body-skeleton"
            : document
              ? "reader-body-placeholder markdown-body"
              : "reader-body-placeholder"
        }
      >
        <Skeleton className="reader-section-skeleton" />
        <div className="reader-paragraph-skeleton">
          <Skeleton className="reader-line-skeleton" />
          <Skeleton className="reader-line-skeleton" />
          <Skeleton className="reader-line-skeleton w-4/5" />
        </div>
        <div className="reader-paragraph-skeleton">
          <Skeleton className="reader-line-skeleton" />
          <Skeleton className="reader-line-skeleton w-11/12" />
          <Skeleton className="reader-line-skeleton w-2/3" />
        </div>
        <Skeleton className="reader-section-skeleton w-1/3" />
        <div className="reader-paragraph-skeleton">
          <Skeleton className="reader-line-skeleton" />
          <Skeleton className="reader-line-skeleton w-3/4" />
        </div>
      </div>
    </div>
  );
}

export function KnowledgeReaderSkeleton({
  label = "Loading / 加载中",
}: {
  label?: string;
}) {
  return (
    <section className="knowledge-reader" role="status" aria-label={label}>
      <div className="knowledge-reader-toolbar" aria-hidden="true">
        <Skeleton className="reader-back-skeleton" />
      </div>
      <PageHeaderSkeleton actions={<KnowledgeReaderActionSkeletons />}>
        <KnowledgeReaderMetadataSkeleton />
      </PageHeaderSkeleton>
      <article className="knowledge-reader-document">
        <KnowledgeContentSkeleton showHeading={false} document />
      </article>
    </section>
  );
}

/** Reserves the icon-only copy and delete slots of the standalone reader. */
export function KnowledgeReaderActionSkeletons() {
  return (
    <>
      <Skeleton as="span" className="reader-icon-skeleton" />
      <Skeleton as="span" className="reader-icon-skeleton" />
    </>
  );
}

/** Mirrors the visible drawer and its backdrop without creating an interactive modal. */
export function KnowledgeReaderPanelSkeleton() {
  return (
    <>
      <span className="knowledge-reader-loading-overlay" aria-hidden="true" />
      <aside
        className="knowledge-reader-sheet knowledge-reader-loading-sheet"
        aria-hidden="true"
      >
        <section className="knowledge-reader" data-panel>
          <SheetHeader className="knowledge-reader-header">
            <div className="knowledge-reader-header-navigation">
              <Skeleton
                as="span"
                className="reader-icon-skeleton knowledge-reader-close"
              />
            </div>
            <KnowledgeReaderTitleSkeleton />
            <KnowledgeReaderMetadataSkeleton />
          </SheetHeader>
          <Separator />
          <article className="knowledge-reader-body">
            <KnowledgeContentSkeleton showHeading={false} />
          </article>
          <Separator />
          <SheetFooter className="knowledge-reader-footer">
            <Skeleton className="reader-delete-placeholder" />
            <Skeleton className="reader-delete-placeholder" />
          </SheetFooter>
        </section>
      </aside>
    </>
  );
}
