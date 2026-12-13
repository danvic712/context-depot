import {
  ClipboardCheckIcon,
  HouseIcon,
  SearchIcon,
  FolderIcon,
  HistoryIcon,
  SettingsIcon,
} from "lucide-react";
import { useTranslation } from "react-i18next";
import { Link, useLocation, useMatches, useNavigation } from "react-router";
import type { NavigationItem, PageHandle } from "@/hooks/use-app-context";
import { cn } from "@/lib/utils";
import { lazy, Suspense, useRef } from "react";
import { useNavigationIndicatorMotion } from "@/hooks/use-navigation-indicator-motion";
import { ReviewCount } from "@/features/reviews/Summary";
import { Brand } from "../Brand";
import { Skeleton } from "../ui/skeleton";
import { FeatureBoundary } from "../feedback/FeatureBoundary";
import "@/styles/sidebar.css";

const ReadinessStatus = lazy(() =>
  import("@/features/home/ReadinessStatus").then((module) => ({
    default: module.ReadinessStatus,
  })),
);

const items = [
  { item: "home", path: "/", Icon: HouseIcon },
  { item: "search", path: "/search", Icon: SearchIcon },
  { item: "spaces", path: "/spaces", Icon: FolderIcon },
  { item: "reviews", path: "/reviews", Icon: ClipboardCheckIcon },
  { item: "activity", path: "/activity", Icon: HistoryIcon },
  { item: "settings", path: "/settings", Icon: SettingsIcon },
] as const;

export function Sidebar() {
  const { t } = useTranslation();
  const handle = (useMatches().at(-1)?.handle ?? {
    page: "home",
    navigation: "home",
  }) as PageHandle;
  const { state } = useLocation();
  const navigation = useNavigation();
  let active: NavigationItem | undefined =
    handle.page === "notFound" ? undefined : handle.navigation;
  if (
    handle.page === "document" &&
    (state?.navigation === "home" ||
      state?.navigation === "search" ||
      state?.navigation === "spaces")
  ) {
    active = state.navigation;
  }
  const destination = items.find(
    ({ path }) => navigation.location?.pathname === path,
  )?.item;
  const target = destination ?? active;
  const nav = useRef<HTMLElement>(null);
  useNavigationIndicatorMotion(nav, target);

  return (
    <aside className="rail">
      <div className="rail-brand">
        <Link
          className="rail-brand-link"
          to="/"
          aria-label={`ContextDepot · ${t("home")}`}
          title={t("home")}
        >
          <Brand />
        </Link>
      </div>
      <nav ref={nav} className="rail-links" aria-label={t("primaryNavigation")}>
        <span className="rail-selection" aria-hidden="true" />
        <span className="rail-selection-mark" aria-hidden="true" />
        {items.map(({ item, path, Icon }) => {
          const pending = navigation.location?.pathname === path;
          return (
            <Link
              key={item}
              to={path}
              data-navigation-item={item}
              aria-current={active === item ? "page" : undefined}
              data-navigation-target={target === item ? "" : undefined}
              className={cn(
                "rail-link",
                target === item && "selected",
                pending && "pending",
                item === "settings" && "rail-settings",
              )}
            >
              <Icon size={20} aria-hidden="true" />
              <span>
                {t(
                  item === "reviews"
                    ? "reviewNavigation"
                    : item === "activity"
                      ? "activityNavigation"
                      : item,
                )}
                {item === "reviews" && <ReviewCount />}
              </span>
              {pending && (
                <span className="sr-only" role="status">
                  {t("loading")}
                </span>
              )}
            </Link>
          );
        })}
      </nav>
      <FeatureBoundary
        fallback={<div className="rail-status">{t("homeUnknown")}</div>}
      >
        <Suspense
          fallback={
            <div className="rail-status">{t("homeReadinessChecking")}</div>
          }
        >
          <ReadinessStatus />
        </Suspense>
      </FeatureBoundary>
    </aside>
  );
}

export function SidebarSkeleton() {
  return (
    <aside className="rail" aria-hidden="true">
      <div className="rail-brand">
        <Brand />
      </div>
      <div className="rail-links">
        {items.map(({ item }) => (
          <div
            key={item}
            className={cn("rail-link", item === "settings" && "rail-settings")}
          >
            <Skeleton className="size-6" />
            <Skeleton className="h-3 w-10" />
          </div>
        ))}
      </div>
      <div className="rail-status">
        <Skeleton className="size-1.5 rounded-full" />
        <Skeleton className="h-3 w-10" />
      </div>
    </aside>
  );
}
