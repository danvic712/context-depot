import { useTranslation } from "react-i18next";
import { SearchShortcut } from "@/components/content/SearchShortcut";
import { PageHeaderSkeleton } from "@/components/content/PageHeader";
import { Skeleton } from "@/components/ui/skeleton";
import { HomeDashboardLayout, HomeHeroLayout } from "./HomeLayout";
import { homeKnowledgeLimit } from "./home-api";

export function KnowledgeSkeleton() {
  return (
    <table className="home-ledger" aria-hidden="true">
      <tbody>
        {Array.from({ length: homeKnowledgeLimit }, (_, index) => (
          <tr key={index}>
            <td className="home-ledger-kind">
              <Skeleton as="span" className="block h-4 w-12" />
            </td>
            <td className="home-ledger-title">
              <Skeleton as="span" className="block h-4 w-2/3" />
            </td>
            <td className="home-ledger-space">
              <Skeleton as="span" className="block h-3 w-24" />
            </td>
            <td className="home-ledger-time">
              <Skeleton as="span" className="ml-auto block h-3 w-12" />
            </td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

export function HomeScopeSkeleton() {
  return (
    <div className="home-scopes" aria-hidden="true">
      {Array.from({ length: 4 }, (_, index) => (
        <Skeleton className="my-3 h-4 w-16" key={index} />
      ))}
    </div>
  );
}

export function HomeHeroSkeleton() {
  const { t, ready } = useTranslation(undefined, { useSuspense: false });
  return (
    <PageHeaderSkeleton title={ready ? t("homeWorkbenchTitle") : undefined}>
      <></>
    </PageHeaderSkeleton>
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
      <HomeDashboardLayout
        aside={
          <div className="home-updates">
            <Skeleton className="h-36 w-full" />
            <Skeleton className="h-64 w-full" />
          </div>
        }
      >
        <section className="home-section">
          <div className="home-section-title">
            <Skeleton className="h-5 w-44" />
            <Skeleton className="h-3 w-20" />
          </div>
          <HomeScopeSkeleton />
          <KnowledgeSkeleton />
        </section>
      </HomeDashboardLayout>
    </div>
  );
}
