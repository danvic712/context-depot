import { useTranslation } from "react-i18next";
import { Link, useLocation } from "react-router";
import { Button } from "@/components/ui/button";
import { type WorkspaceSummary } from "@/features/spaces/workspace-summary";

export function KnowledgeEmptyState({
  spaces,
}: {
  spaces?: WorkspaceSummary[];
}) {
  const { t } = useTranslation();
  const location = useLocation();
  const workspace = spaces?.[0];
  return (
    <div className="home-empty-knowledge">
      <div className="home-empty-knowledge-intro">
        <h3>{t("homeKnowledgeEmpty")}</h3>
        <p>{t("homeKnowledgeEmptyHint")}</p>
      </div>
      <div className="home-knowledge-prompts">
        <div>
          <h4>{t("homeSaveContext")}</h4>
          <p>{t("homeSaveContextHint")}</p>
          <span className="home-example">{t("homeContextExample")}</span>
        </div>
        <div>
          <h4>{t("homeSaveDocument")}</h4>
          <p>{t("homeSaveDocumentHint")}</p>
          <span className="home-example">{t("homeDocumentExample")}</span>
        </div>
      </div>
      <div className="home-knowledge-next">
        <p>
          {workspace
            ? t("homeChooseSpaceHint", {
                name: workspace.name,
                path: workspace.path,
              })
            : t(spaces ? "homeCreateBeforeSave" : "homeSaveThroughMcp")}
        </p>
        {workspace && (
          <Button variant="outline" asChild>
            <Link
              to={`/spaces/${workspace.id}`}
              state={{
                from: location.pathname + location.search,
                navigation: "home",
              }}
            >
              {t("homeOpenSpace")}
            </Link>
          </Button>
        )}
      </div>
    </div>
  );
}
