import { KnowledgeReadingProvider } from "./features/knowledge/KnowledgeReadingProvider";
import { stripDisplayParams } from "@/lib/display-query";
import {
  useCallback,
  useEffect,
  useMemo,
  useState,
  useRef,
  lazy,
  Suspense,
  type ReactNode,
} from "react";
import {
  ScrollRestoration,
  Outlet,
  useMatches,
  useNavigation,
  useLocation,
  useNavigate,
  useSearchParams,
  useLoaderData,
  useRevalidator,
} from "react-router";
import { useTranslation } from "react-i18next";
import type { Lang } from "@/lib/i18n";
import { useAppearanceSettings } from "./hooks/use-appearance-settings";
import { useDelayedDestination } from "./hooks/use-delayed-destination";
import { RequestFeedback } from "./components/feedback/RequestFeedback";
import { AppShell } from "./components/layout/AppShell";
import { AppLoading, RouteLoading } from "./components/feedback/RouteFeedback";
import { routeLoadingLayout } from "@/lib/route-loading-layout";
import type { AppContext, PageHandle } from "./hooks/use-app-context";
import { normalizeKnowledgeParams } from "./features/knowledge/query-params";
import { FeatureBoundary } from "./components/feedback/FeatureBoundary";
import { SearchDialogFailure } from "./features/knowledge/SearchDialogFailure";
import type { SetupGate } from "./features/setup/setup-loader";
import type { SetupStatus } from "./features/setup/setup-api";
import { SetupFrame } from "./features/setup/SetupFrame";
import { rememberSetupAppearance } from "./features/settings/appearance-preferences";
import { StartupError } from "./components/feedback/StartupError";
import type { RequestFailureKind } from "./lib/request-failure";
import {
  ActivitySessionContext,
  type ActivitySession,
} from "./features/activity/activity-session";

const startupFailureReasonKeys = {
  network: "startupNetworkError",
  timeout: "startupTimeoutError",
  forbidden: "startupAccessError",
  notFound: "startupStatusError",
  unavailable: "startupServiceError",
  invalidResponse: "startupResponseError",
  invalidQuery: "startupStatusError",
  unknown: "startupUnknownError",
} as const satisfies Record<RequestFailureKind, string>;

const routeLoadingDelayMs = 120;
// The settings placeholder replaces the whole page. Allow brief navigations to finish without it.
const settingsLoadingDelayMs = 320;

const KnowledgeSearchDialog = lazy(
  () => import("./features/knowledge/KnowledgeSearchDialog"),
);

function RouteContent({
  skipEnter,
  children,
}: {
  skipEnter: boolean;
  children: ReactNode;
}) {
  const [skip] = useState(skipEnter);
  return (
    <div className="route-content" data-skip-enter={skip || undefined}>
      {children}
    </div>
  );
}

export default function App() {
  const gate = useLoaderData<SetupGate | null>();
  const revalidator = useRevalidator();
  const [activitySession] = useState<ActivitySession>(() => ({
    positions: new Map(),
    closeBackgrounds: new Map(),
  }));
  const [setupOverride, setSetupOverride] = useState<{
    source: typeof gate;
    status: SetupStatus;
  }>();
  const setup =
    setupOverride?.source === gate ? setupOverride.status : gate?.status;
  const [searchDialog, setSearchDialog] = useState<{
    query: string;
    session: number;
  } | null>(null);
  const searchOrigin = useRef<HTMLElement | null>(null);
  const openSearch = useCallback((query = "") => {
    searchOrigin.current =
      document.activeElement instanceof HTMLElement
        ? document.activeElement
        : null;
    setSearchDialog({ query, session: Date.now() });
  }, []);
  const { t, i18n } = useTranslation();
  const {
    theme,
    language: lang,
    languagePending,
    appearancePending,
    appearanceError,
    appearanceRefreshPending,
    refreshAppearance,
    onTheme: changeTheme,
    onLanguage: changeLang,
  } = useAppearanceSettings(
    !!gate?.error || (!!setup && setup.state !== "completed"),
  );
  const location = useLocation();
  const navigate = useNavigate();
  const [rawParams, setParams] = useSearchParams();
  const params = useMemo(
    () => stripDisplayParams(normalizeKnowledgeParams(rawParams)),
    [rawParams],
  );
  const matched = useMatches().at(-1);
  const handle = (matched?.handle ?? {
    page: "home",
    title: "home",
    navigation: "home",
  }) as PageHandle;
  const page = handle.page;
  const spaceRouteKey = matched?.params.spaceId
    ? `/spaces/${matched.params.spaceId}`
    : undefined;
  const routeKey =
    page === "reviews" ? "/reviews" : (spaceRouteKey ?? location.pathname);
  const navigation = useNavigation();
  const changingPage =
    navigation.state === "loading" &&
    navigation.location?.pathname !== location.pathname;
  const inSpaces = (path?: string) =>
    path === "/spaces" || path?.startsWith("/spaces/");
  const staysInSpaces =
    inSpaces(location.pathname) && inSpaces(navigation.location?.pathname);
  const pendingDestination =
    changingPage && !staysInSpaces ? navigation.location : undefined;
  const visibleDestination = useDelayedDestination(
    pendingDestination,
    pendingDestination?.pathname === "/settings"
      ? settingsLoadingDelayMs
      : routeLoadingDelayMs,
  );
  const loadingDestination =
    visibleDestination === pendingDestination ? pendingDestination : undefined;
  const layoutPage = loadingDestination
    ? routeLoadingLayout(loadingDestination.pathname)
    : page;
  useEffect(() => {
    // Activity owns its shareable query and validates it independently.
    if (
      page !== "activity" &&
      page !== "reviews" &&
      params.toString() !== rawParams.toString()
    ) {
      setParams(params, {
        replace: true,
        state: location.state,
        preventScrollReset: true,
      });
    }
  }, [page, params, rawParams, setParams, location.state]);
  const activeLang: Lang = i18n.resolvedLanguage === "zh" ? "zh" : "en";
  useEffect(() => {
    document.documentElement.lang = activeLang === "zh" ? "zh-CN" : "en";
    if (page !== "document")
      document.title = `ContextDepot · ${t(handle.title)}`;
  }, [activeLang, handle.title, page, t]);
  useEffect(() => {
    const key = (e: KeyboardEvent) => {
      if ((e.metaKey || e.ctrlKey) && e.key.toLowerCase() === "k") {
        if (page === "setup" || gate?.error) return;
        e.preventDefault();
        if (!document.querySelector("[role=dialog]")) {
          if (page === "search")
            document.getElementById("knowledge-search")?.focus();
          else openSearch();
        }
      }
    };
    addEventListener("keydown", key);
    return () => removeEventListener("keydown", key);
  }, [openSearch, page, gate?.error]);
  useEffect(() => {
    if (
      page === "search" &&
      location.state?.focusSearch &&
      navigation.state === "idle"
    ) {
      document.getElementById("knowledge-search")?.focus();
    }
  }, [page, location.state, navigation.state]);
  const context: AppContext = {
    onSearch: openSearch,
    theme,
    language: lang,
    languagePending,
    appearancePending,
    onTheme: changeTheme,
    onLanguage: changeLang,
  };
  const appearanceFeedback = appearanceError &&
    !gate?.error &&
    page !== "setup" && (
      <RequestFeedback
        className="appearance-error"
        title={t("requestAppearanceError")}
        description={t("requestAppearanceWhy")}
        onRetry={refreshAppearance}
        pending={appearanceRefreshPending}
        compact
      />
    );
  if (loadingDestination?.pathname === "/setup")
    return <AppLoading pathname="/setup" />;
  if (gate?.error || page === "setup") {
    return (
      <>
        <ScrollRestoration />
        <SetupFrame
          preferences={context}
          feedback={appearanceFeedback}
          skipEnter={
            page === "setup" &&
            (location.key === "default" ||
              visibleDestination?.key === location.key)
          }
        >
          {gate?.error ? (
            <StartupError
              title={t("setupCheckError")}
              description={t(startupFailureReasonKeys[gate.error.kind])}
              action={t("retry")}
              pendingLabel={t("requestRetrying")}
              onRetry={
                gate.error.retryable
                  ? async () => {
                      await Promise.all([
                        revalidator.revalidate(),
                        appearanceError && refreshAppearance(),
                      ]);
                    }
                  : undefined
              }
              pending={revalidator.state !== "idle" || appearanceRefreshPending}
            />
          ) : (
            setup && (
              <Outlet
                context={{
                  ...context,
                  setup,
                  onSetupChanged: (status: SetupStatus) => {
                    if (status.state === "completed")
                      rememberSetupAppearance({ theme, language: lang });
                    setSetupOverride({ source: gate, status });
                  },
                }}
              />
            )
          )}
        </SetupFrame>
      </>
    );
  }
  return (
    <KnowledgeReadingProvider>
      {searchDialog && (
        <FeatureBoundary
          key={searchDialog.session}
          fallback={
            <SearchDialogFailure
              onClose={() => setSearchDialog(null)}
              onRestoreFocus={() => searchOrigin.current?.focus()}
            />
          }
        >
          <Suspense fallback={null}>
            <KnowledgeSearchDialog
              key={searchDialog.session}
              initialQuery={searchDialog.query}
              onClose={() => setSearchDialog(null)}
              onRestoreFocus={() => searchOrigin.current?.focus()}
              onOpenPage={({ query, workspace, type }) => {
                const next = new URLSearchParams();
                if (query.trim()) next.set("q", query.trim());
                if (workspace) next.set("workspace", workspace);
                if (type !== "all")
                  next.set(
                    "type",
                    type === "context" ? "contexts" : "documents",
                  );
                setSearchDialog(null);
                void navigate(`/search${next.size ? `?${next}` : ""}`, {
                  state: { focusSearch: true },
                });
              }}
            />
          </Suspense>
        </FeatureBoundary>
      )}
      <ScrollRestoration />
      <AppShell
        preferences={context}
        home={layoutPage === "home"}
        page={layoutPage}
        pending={changingPage}
        onSearch={() =>
          page === "search"
            ? document.getElementById("knowledge-search")?.focus()
            : openSearch()
        }
        feedback={appearanceFeedback}
      >
        {loadingDestination ? (
          <RouteLoading
            pathname={loadingDestination.pathname}
            search={loadingDestination.search}
          />
        ) : (
          <RouteContent
            key={routeKey}
            skipEnter={
              visibleDestination?.key === location.key ||
              (page === "settings" &&
                (location.key === "default" || !!location.hash))
            }
          >
            <ActivitySessionContext value={activitySession}>
              <Outlet context={context} />
            </ActivitySessionContext>
          </RouteContent>
        )}
      </AppShell>
    </KnowledgeReadingProvider>
  );
}
