import { PageHeaderSkeleton } from "@/components/content/PageHeader";
import { Skeleton } from "@/components/ui/skeleton";
import { Card } from "@/components/ui/card";
import "./reviews.css";

/** Reserve one row for each pending issue without exposing stale titles. */
export function ReviewRowsSkeleton({ count = 5 }: { count?: number }) {
  return (
    <section aria-hidden="true" className="review-rows-skeleton">
      {Array.from({ length: count }, (_, index) => (
        <article className="review-row-placeholder" key={index}>
          <Skeleton className="size-4" as="span" />
          <Skeleton className="size-4" as="span" />
          <section className="grid gap-2">
            <Skeleton className={index % 2 ? "h-4 w-3/4" : "h-4 w-3/5"} />
            <Skeleton className="h-3 w-1/2" />
            <Skeleton className="h-5 w-28" />
          </section>
          {[1, 2, 3, 4].map((n) => (
            <Skeleton
              as="span"
              key={n}
              className="review-cell-placeholder h-4 w-2/3"
            />
          ))}
        </article>
      ))}
    </section>
  );
}

/** Keep title, comparison and editor aligned as the selected record loads. */
export function ReviewDetailSkeleton() {
  return (
    <section className="review-detail-skeleton" aria-hidden="true">
      <section className="review-compare">
        {[0, 1].map((i) => (
          <article key={i}>
            <Skeleton className="h-5 w-28" />
            <Skeleton className="h-4 w-4/5" />
            <Skeleton className="h-4 w-1/2" />
          </article>
        ))}
      </section>
      <section className="review-footer review-actions">
        <Skeleton className="h-9 w-24" />
        <Skeleton className="h-9 w-44 max-w-full" />
      </section>
    </section>
  );
}

/** Match the responsive queue and inline comparison during route navigation. */
export function ReviewRouteSkeleton({ detail }: { detail: boolean }) {
  if (detail)
    return (
      <section className="review-workbench" aria-hidden="true">
        <PageHeaderSkeleton actions={<Skeleton className="h-10 w-28" />} />
        <Card className="review-card review-single">
          <section className="review-loading">
            <ReviewDetailSkeleton />
          </section>
        </Card>
      </section>
    );
  return (
    <section className="review-workbench" aria-hidden="true">
      <PageHeaderSkeleton actions={<Skeleton className="h-10 w-28" />} />
      <section className="review-filters">
        <Skeleton className="review-search h-10" />
        {Array.from({ length: 6 }, (_, i) => (
          <Skeleton key={i} className="h-10 w-28 max-w-full" />
        ))}
      </section>
      <Card className="review-card review-queue">
        <section className="review-rows">
          <Skeleton className="review-columns h-11" />
          <ReviewRowsSkeleton />
        </section>
      </Card>
    </section>
  );
}
