import { useTranslation } from "react-i18next";
import { ArrowRightIcon, PlugIcon } from "lucide-react";
import { SearchShortcut } from "@/components/content/SearchShortcut";
import { PageHeaderSkeleton } from "@/components/content/PageHeader";
import { WorkspaceCardSkeleton } from "@/features/spaces/WorkspaceCard";
import { Skeleton } from "@/components/ui/skeleton";
import {
  HomeDashboardLayout,
  HomeGuideLayout,
  HomeHeroLayout,
} from "./HomeLayout";

export function WorkspaceSkeleton() {
  return (
    <div className="workspace-grid" aria-hidden="true">
      {Array.from({ length: 3 }, (_, index) => (
        <WorkspaceCardSkeleton key={index} />
      ))}
      <WorkspaceCardSkeleton create />
    </div>
  );
}

export function KnowledgeSkeleton() {
  return (
    <ul className="home-knowledge-list" aria-hidden="true">
      {Array.from({ length: 3 }, (_, index) => (
        <li key={index}>
          <section className="home-knowledge-row">
            <Skeleton as="span" className="home-knowledge-icon" />
            <span className="home-knowledge-copy">
              <strong>
                <Skeleton as="span" className="block h-4 w-2/3" />
              </strong>
              <span className="home-knowledge-meta">
                <Skeleton as="span" className="h-3 w-1/2" />
              </span>
            </span>
            <Skeleton
              as="span"
              className="home-knowledge-time-skeleton h-3 w-12"
            />
            <ArrowRightIcon className="home-row-arrow" aria-hidden="true" />
          </section>
        </li>
      ))}
    </ul>
  );
}

function GuideSkeleton() {
  return (
    <HomeGuideLayout title={<Skeleton className="h-5 w-4/5" />}>
      <ol className="home-guide-tips">
        {Array.from({ length: 4 }, (_, index) => (
          <li className="home-about-row" key={index}>
            <Skeleton className="size-5 shrink-0" />
            <div className="home-skeleton-lines grow">
              <Skeleton className="mb-1 h-4 w-3/4" />
              <Skeleton className="h-3 w-full" />
              <Skeleton className="h-3 w-4/5" />
            </div>
          </li>
        ))}
      </ol>
      <section className="home-mcp-guide">
        <h3 className="home-mcp-title">
          <PlugIcon aria-hidden="true" />
          <Skeleton as="span" className="h-5 w-32" />
        </h3>
        <section className="home-mcp-content">
          <p>
            <Skeleton as="span" className="block h-4 w-4/5" />
          </p>
          <dl>
            {[0, 1].map((row) => (
              <div key={row}>
                <dt>
                  <Skeleton as="span" className="block h-3 w-20" />
                </dt>
                <dd>
                  <Skeleton as="span" className="block h-5 w-28" />
                </dd>
              </div>
            ))}
          </dl>
          <p className="home-mcp-access">
            <Skeleton as="span" className="block h-4 w-4/5" />
          </p>
        </section>
      </section>
    </HomeGuideLayout>
  );
}

export function HomeHeroSkeleton() {
  const { t, ready } = useTranslation(undefined, { useSuspense: false });
  return (
    <PageHeaderSkeleton
      title={ready ? t("hero") : undefined}
      description={ready ? t("heroSub") : undefined}
    />
  );
}

export function HomeSkeleton() {
  return (
    <div className="home-skeleton" aria-hidden="true">
      <HomeHeroLayout
        search={
          <div className="search-box">
            <div className="search-input-group home-search-skeleton">
              <Skeleton className="size-5 shrink-0" />
              <Skeleton className="h-4 w-1/3" />
              <SearchShortcut className="home-search-shortcut invisible" />
              <Skeleton className="home-search-button-skeleton" />
            </div>
          </div>
        }
      >
        <HomeHeroSkeleton />
      </HomeHeroLayout>
      <HomeDashboardLayout guide={<GuideSkeleton />}>
        <section className="home-section">
          <div className="home-section-title">
            <Skeleton className="h-5 w-28" />
            <Skeleton className="h-4 w-24" />
          </div>
          <WorkspaceSkeleton />
        </section>
        <section className="home-section">
          <div className="home-section-title">
            <Skeleton className="h-5 w-44" />
            <Skeleton className="h-3 w-20" />
          </div>
          <KnowledgeSkeleton />
        </section>
      </HomeDashboardLayout>
    </div>
  );
}
