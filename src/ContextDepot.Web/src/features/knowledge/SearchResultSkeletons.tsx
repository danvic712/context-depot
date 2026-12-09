import { Skeleton } from "@/components/ui/skeleton";

function SearchResultTextSkeleton({ recent = false }: { recent?: boolean }) {
  return (
    <div className="search-result-text">
      <strong>
        <Skeleton as="span" className="search-result-title-skeleton" />
      </strong>
      <div className="search-result-meta">
        <Skeleton className="h-[1lh] w-12" />
        <span aria-hidden="true">·</span>
        <Skeleton className="h-[1lh] w-24 max-w-full" />
        {recent && (
          <span className="search-result-date-skeleton">
            <Skeleton
              as="span"
              className="inline-block h-[1lh] w-20 align-top"
            />
          </span>
        )}
      </div>
      {!recent && (
        <p>
          <Skeleton
            as="span"
            className="inline-block h-[1lh] w-4/5 align-top"
          />
        </p>
      )}
    </div>
  );
}

export function SearchResultsSkeleton({
  recent = false,
}: {
  recent?: boolean;
}) {
  return (
    <ul className="search-result-rows" aria-hidden="true">
      {[0, 1, 2].map((index) => (
        <li key={index}>
          <div className="search-result-row search-result-skeleton">
            <span className="search-result-icon">
              <Skeleton as="span" className="size-5" />
            </span>
            <SearchResultTextSkeleton recent={recent} />
            <Skeleton className="search-row-chevron" />
          </div>
        </li>
      ))}
    </ul>
  );
}

export function SearchDialogResultsSkeleton() {
  return (
    <div
      data-slot="command-group"
      className="overflow-hidden p-1"
      aria-hidden="true"
    >
      {[0, 1, 2].map((index) => (
        <div key={index} className="search-result-item search-result-skeleton">
          <Skeleton className="search-dialog-result-icon-skeleton size-4 shrink-0" />
          <SearchResultTextSkeleton />
        </div>
      ))}
    </div>
  );
}
