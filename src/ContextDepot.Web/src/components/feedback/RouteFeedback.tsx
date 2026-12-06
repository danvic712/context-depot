import { isRouteErrorResponse, useRouteError } from "react-router";
import { PageState } from "./PageState";
import { SpacesSkeleton } from "@/features/spaces/SpacesSkeleton";
import { SettingsSkeleton } from "@/features/settings/SettingsSkeleton";
import { useTranslation } from "react-i18next";
import { SidebarSkeleton } from "@/components/layout/Sidebar";
import { Skeleton } from "@/components/ui/skeleton";
import { PageHeaderSkeleton } from "@/components/content/PageHeader";
import { routeLoadingLayout } from "@/lib/route-loading-layout";
import { HomeSkeleton } from "@/features/home/HomeSkeleton";
import { SearchPageSkeleton } from "@/features/knowledge/SearchSkeleton";
import { KnowledgeReaderSkeleton } from "@/features/knowledge/KnowledgeReaderSkeleton";
import "@/styles/header.css";
import { SetupSkeleton } from "@/features/setup/SetupSkeleton";
import { ActivityLedgerSkeleton } from "@/features/activity/activity-skeletons";

function RouteSkeleton({
  pathname,
  search = "",
}: {
  pathname: string;
  search?: string;
}) {
  if (
    /^\/(?:knowledge|spaces\/[^/]+)\/(contexts|documents)\/[^/]+$/.test(
      pathname,
    )
  )
    return <KnowledgeReaderSkeleton />;
  if (pathname === "/") return <HomeSkeleton />;
  if (pathname === "/activity") return <ActivityRouteSkeleton />;
  if (pathname === "/search") return <SearchPageSkeleton />;
  if (pathname === "/settings") return <SettingsSkeleton />;
  if (/^\/spaces(?:\/[^/]+(?:\/archived)?)?$/.test(pathname))
    return (
      <SpacesSkeleton
        detail={pathname !== "/spaces"}
        archived={pathname.endsWith("/archived")}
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
        actions={
          <span className="grid h-11 content-center">
            <Skeleton as="span" className="h-4 w-36" />
          </span>
        }
      />
      <ActivityLedgerSkeleton label="" />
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
  if (
    /^\/(?:knowledge|spaces\/[^/]+)\/(contexts|documents)\/[^/]+$/.test(
      pathname,
    )
  )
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
  if (pathname === "/setup") return <SetupSkeleton />;
  const layout = routeLoadingLayout(pathname);
  return (
    <div className="shell startup-loading" aria-busy="true">
      <SidebarSkeleton />
      <div className={`frame${layout === "home" ? " frame-home" : ""}`}>
        <div className="topbar" aria-hidden="true">
          <div className="brand-lockup">
            <Skeleton className="h-5 w-28" />
            <div className="loading-tagline">
              <Skeleton className="h-3 w-48" />
            </div>
          </div>
          <div className="top-controls">
            <Skeleton className="loading-preference" />
            <Skeleton className="loading-preference" />
          </div>
        </div>
        <main
          className={`page ${layout}`}
          role="status"
          aria-label="Loading / 加载中"
        >
          <RouteSkeleton pathname={pathname} search={search} />
        </main>
      </div>
    </div>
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
