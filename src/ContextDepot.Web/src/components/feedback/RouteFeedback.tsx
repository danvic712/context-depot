import { ReviewRouteSkeleton } from "@/features/reviews/ReviewSkeleton";
import { isRouteErrorResponse, useRouteError } from "react-router";
import { PageState } from "./PageState";
import { SpacesSkeleton } from "@/features/spaces/SpacesSkeleton";
import { SettingsSkeleton } from "@/features/settings/SettingsSkeleton";
import { I18nextProvider, useTranslation } from "react-i18next";
import i18n from "@/lib/i18n";
import { SidebarSkeleton } from "@/components/layout/Sidebar";
import { HeaderSkeleton } from "@/components/layout/Header";
import { Skeleton } from "@/components/ui/skeleton";
import { PageHeaderSkeleton } from "@/components/content/PageHeader";
import { routeLoadingLayout } from "@/lib/route-loading-layout";
import {
  scopedReaderPath,
  spacesPath,
  standaloneReaderPath,
} from "@/lib/route-shape";
import { HomeSkeleton } from "@/features/home/HomeSkeleton";
import { SearchPageSkeleton } from "@/features/knowledge/SearchSkeleton";
import {
  KnowledgeReaderPanelSkeleton,
  KnowledgeReaderSkeleton,
} from "@/features/knowledge/KnowledgeReaderSkeleton";
import { SetupSkeleton } from "@/features/setup/SetupSkeleton";
import {
  ActivityAvailabilitySkeleton,
  ActivityLedgerSkeleton,
  ActivityRefreshSkeleton,
} from "@/features/activity/activity-skeletons";

function RouteSkeleton({
  pathname,
  search = "",
}: {
  pathname: string;
  search?: string;
}) {
  if (standaloneReaderPath.test(pathname)) return <KnowledgeReaderSkeleton />;
  if (scopedReaderPath.test(pathname))
    return (
      <>
        <SpacesSkeleton view="knowledge" search={search} />
        <KnowledgeReaderPanelSkeleton />
      </>
    );
  if (pathname === "/") return <HomeSkeleton />;
  if (routeLoadingLayout(pathname) === "reviews")
    return (
      <ReviewRouteSkeleton detail={pathname.startsWith("/reviews/issues/")} />
    );
  if (pathname === "/activity") return <ActivityRouteSkeleton />;
  if (pathname === "/search") return <SearchPageSkeleton search={search} />;
  if (pathname === "/settings") return <SettingsSkeleton />;
  if (spacesPath.test(pathname))
    return (
      <SpacesSkeleton
        view={
          pathname === "/spaces"
            ? "directory"
            : pathname.endsWith("/archived")
              ? "archived"
              : pathname.endsWith("/children")
                ? "children"
                : "knowledge"
        }
        search={search}
      />
    );
  return (
    <div aria-hidden="true">
      <Skeleton className="h-16 w-2/3" />
      <Skeleton className="mt-6 h-48 w-full" />
    </div>
  );
}

/** Route-level placeholder for the activity workbench, mirroring its loaded geometry. */
function ActivityRouteSkeleton() {
  const { t, ready } = useTranslation("activity", {
    keyPrefix: "page",
    useSuspense: false,
  });
  return (
    <section className="activity-route-skeleton">
      <PageHeaderSkeleton
        title={ready ? t("title") : undefined}
        description={ready ? t("description") : undefined}
        actions={<ActivityAvailabilitySkeleton />}
      />
      <section aria-hidden="true" className="activity-tabs grid min-w-0 gap-4">
        <header className="activity-tab-bar">
          <Skeleton as="span" className="h-4 w-16" />
          <Skeleton as="span" className="h-4 w-16" />
          <span className="activity-refresh">
            <ActivityRefreshSkeleton />
          </span>
        </header>
        <ActivityLedgerSkeleton label="" />
      </section>
    </section>
  );
}

export function RouteLoading({
  pathname,
  search,
}: {
  pathname: string;
  search?: string;
}) {
  const { t } = useTranslation();
  if (standaloneReaderPath.test(pathname))
    return <KnowledgeReaderSkeleton label={t("loading")} />;
  return (
    <div role="status" aria-label={t("loading")}>
      <RouteSkeleton pathname={pathname} search={search} />
    </div>
  );
}

export function AppLoading({
  pathname = typeof window === "undefined" ? "/" : window.location.pathname,
  search = typeof window === "undefined" ? "" : window.location.search,
}: {
  pathname?: string;
  search?: string;
}) {
  const layout = routeLoadingLayout(pathname);
  return (
    <I18nextProvider i18n={i18n}>
      {pathname === "/setup" ? (
        <SetupSkeleton />
      ) : (
        <div className="shell startup-loading" aria-busy="true">
          <SidebarSkeleton />
          <div className={`frame${layout === "home" ? " frame-home" : ""}`}>
            <HeaderSkeleton />
            <main
              className={`page ${layout}`}
              role="status"
              aria-label="Loading / 加载中"
            >
              <RouteSkeleton pathname={pathname} search={search} />
            </main>
          </div>
        </div>
      )}
    </I18nextProvider>
  );
}

export function PageRouteError() {
  const error = useRouteError();
  const kind =
    isRouteErrorResponse(error) && error.status === 404
      ? "notFound"
      : isRouteErrorResponse(error) && error.status === 403
        ? "forbidden"
        : "error";
  return <PageState kind={kind} />;
}

export function RouteError() {
  return (
    <main className="page">
      <PageRouteError />
    </main>
  );
}
