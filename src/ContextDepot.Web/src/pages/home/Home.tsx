import { useTranslation } from "react-i18next";
import { Link, useNavigate, useSearchParams } from "react-router";
import {
  FileTextIcon,
  MessageSquareTextIcon,
  SlidersHorizontalIcon,
} from "lucide-react";
import { PageHeader } from "@/components/content/PageHeader";
import { Button } from "@/components/ui/button";
import { SearchBox } from "@/features/knowledge/SearchBox";
import { useHomeCollections } from "@/features/home/use-home-collections";
import { KnowledgeEmptyState } from "@/features/home/KnowledgeEmptyState";
import { CreateWorkspaceDialog } from "@/features/home/CreateWorkspaceDialog";
import { HomeReviews } from "@/features/reviews/Summary";
import { HomeActivity } from "@/features/home/HomeActivity";
import {
  HomeHeroSkeleton,
  HomeScopeSkeleton,
  KnowledgeSkeleton,
} from "@/features/home/HomeSkeleton";
import {
  CollectionError,
  RecentKnowledge,
  WorkspaceEmptyState,
} from "@/features/home/HomeCollections";
import {
  HomeDashboardLayout,
  HomeHeroLayout,
} from "@/features/home/HomeLayout";

const quickLinks = [
  ["homeDocument", "/search?type=documents", FileTextIcon],
  [
    "homeKindDecision",
    "/search?type=contexts&kind=decision",
    MessageSquareTextIcon,
  ],
  [
    "homeKindPreference",
    "/search?type=contexts&kind=preference",
    SlidersHorizontalIcon,
  ],
] as const;

export function Home() {
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const { t, i18n } = useTranslation();
  const count = new Intl.NumberFormat(i18n.resolvedLanguage);
  const {
    spaces,
    spaceItems,
    selected,
    spacesPending,
    spacesEmpty,
    heroPending,
    globallyEmpty,
    resolvingScope,
    collection,
    knowledgePending,
    items,
  } = useHomeCollections(params.get("workspace"));

  function scopeLink(path?: string) {
    const next = new URLSearchParams(params);
    if (path) next.set("workspace", path);
    else next.delete("workspace");
    const search = next.toString();
    return search ? `?${search}` : "/";
  }

  return (
    <>
      {(spacesPending || knowledgePending) && (
        <span className="sr-only" role="status">
          {t("loading")}
        </span>
      )}
      <HomeHeroLayout
        search={
          <SearchBox
            value=""
            home
            placeholder={t("homeSearchAllSpaces")}
            onSearch={(query) => {
              void navigate(`/search?${new URLSearchParams({ q: query })}`, {
                state: { focusSearch: true },
              });
            }}
          />
        }
        shortcuts={
          !globallyEmpty && (
            <nav className="home-quick-links" aria-label={t("homeQuickBrowse")}>
              <span>{t("homeQuickBrowse")}</span>
              {quickLinks.map(([label, path, Icon]) => (
                <Link key={label} to={path}>
                  <Icon aria-hidden="true" />
                  {t(label)}
                </Link>
              ))}
            </nav>
          )
        }
      >
        {heroPending ? (
          <HomeHeroSkeleton />
        ) : (
          <PageHeader
            title={t(globallyEmpty ? "homeEmptyHero" : "homeWorkbenchTitle")}
            description={globallyEmpty ? t("homeEmptyHeroSub") : undefined}
          />
        )}
      </HomeHeroLayout>
      <HomeDashboardLayout
        aside={
          <div className="home-updates">
            <HomeReviews />
            <HomeActivity />
          </div>
        }
      >
        <section
          className="home-section"
          aria-labelledby="home-knowledge-title"
        >
          <div className="home-section-title">
            <h2 id="home-knowledge-title">{t("recent")}</h2>
            <div className="home-section-actions">
              {!spacesPending && (!spacesEmpty || !globallyEmpty) && (
                <CreateWorkspaceDialog onCreated={spaces.refresh} />
              )}
              <Button variant="link" asChild>
                <Link to="/spaces">{t("homeViewSpaces")}</Link>
              </Button>
            </div>
          </div>
          <div className="home-scope-region" aria-busy={spaces.pending}>
            {spaces.error && (
              <CollectionError
                title={t("homeSpacesLoadError")}
                failure={spaces.error}
                pending={spaces.pending}
                stale={!!spaces.data}
                onRetry={spaces.refresh}
              />
            )}
            {spacesPending && <HomeScopeSkeleton />}
            {spaceItems.length > 0 && (
              <nav className="home-scopes" aria-label={t("homeBrowseSpaces")}>
                <Link
                  to={scopeLink()}
                  aria-current={!selected ? "true" : undefined}
                  preventScrollReset
                >
                  {t("homeAllSpaces")}
                </Link>
                {spaceItems.map((space) => (
                  <Link
                    key={space.id}
                    to={scopeLink(space.path)}
                    aria-current={
                      space.id === selected?.id ? "true" : undefined
                    }
                    preventScrollReset
                  >
                    <span>{space.name}</span>
                    <span
                      className="home-scope-count"
                      title={t("spaceCountsHint")}
                    >
                      {count.format(space.contextCount + space.documentCount)}
                    </span>
                  </Link>
                ))}
              </nav>
            )}
            {spacesEmpty && globallyEmpty && (
              <WorkspaceEmptyState onCreated={spaces.refresh} />
            )}
          </div>
          <div
            className="home-section-content"
            aria-busy={knowledgePending || collection.pending}
          >
            {!resolvingScope && collection.error && (
              <CollectionError
                title={t("homeKnowledgeLoadError")}
                failure={collection.error}
                pending={collection.pending}
                stale={!!collection.data}
                onRetry={collection.refresh}
              />
            )}
            {knowledgePending ? (
              <KnowledgeSkeleton />
            ) : !selected && globallyEmpty ? (
              !spacesEmpty && (
                <KnowledgeEmptyState spaces={spaces.data?.items} />
              )
            ) : (
              (!collection.error || collection.data) && (
                <div className="home-knowledge-surface">
                  {items.length > 0 ? (
                    <RecentKnowledge items={items} />
                  ) : (
                    <p className="home-scope-empty">
                      {t("homeSpaceKnowledgeEmpty")}
                    </p>
                  )}
                  <div className="home-knowledge-footer">
                    {items.length > 0 && (
                      <span>{t("homeRecentlyUpdated")}</span>
                    )}
                    {selected ? (
                      <Link
                        to={`/spaces/${selected.id}`}
                        state={{
                          from: `/${scopeLink(selected.path)}`,
                          navigation: "home",
                        }}
                      >
                        {t("homeOpenNamedSpace", { name: selected.name })}
                      </Link>
                    ) : (
                      <Link to="/search">{t("homeBrowseMoreKnowledge")}</Link>
                    )}
                  </div>
                </div>
              )
            )}
          </div>
        </section>
      </HomeDashboardLayout>
    </>
  );
}
