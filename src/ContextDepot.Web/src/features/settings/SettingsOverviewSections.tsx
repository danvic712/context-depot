import type { ReactNode } from "react";
import {
  ChevronRightIcon,
  DatabaseIcon,
  FileTextIcon,
  FolderIcon,
  InfoIcon,
  NetworkIcon,
  SearchIcon,
} from "lucide-react";
import { useTranslation } from "react-i18next";
import { Skeleton } from "@/components/ui/skeleton";
import { SettingsSection } from "@/pages/settings/SettingsSection";
import type { SettingsOverview } from "./settings-api";
import { SettingsStatus } from "./SettingsStatus";

type OverviewSectionProps = {
  overview?: SettingsOverview;
  loading?: boolean;
  placeholder?: boolean;
};

function overviewCopy(text: string, placeholder?: boolean) {
  return placeholder ? (
    <span className="settings-placeholder-text">{text}</span>
  ) : (
    text
  );
}

function OverviewStatus({
  state,
  loading,
}: {
  state: string;
  loading?: boolean;
}) {
  return loading ? (
    <span className="status-badge settings-overview-status" aria-hidden="true">
      <Skeleton as="span" className="block h-3 w-8" />
    </span>
  ) : (
    <SettingsStatus state={state} />
  );
}

/** Shares the storage layout while the overview statuses are loading. */
export function SettingsStorage({
  overview,
  loading,
  placeholder,
  feedback,
}: OverviewSectionProps & { feedback?: ReactNode }) {
  const { t } = useTranslation(undefined, { useSuspense: false });
  return (
    <SettingsSection
      id="storage"
      title={t("storage")}
      detail={t("storageWhy")}
      icon={DatabaseIcon}
      placeholder={placeholder}
    >
      {feedback}
      <div className="settings-storage-grid">
        {(
          [
            {
              title: "structured",
              why: "structuredWhy",
              icon: FolderIcon,
              storage: "PostgreSQL",
              state: overview?.databaseState,
            },
            {
              title: "documents",
              why: "documentsWhy",
              icon: FileTextIcon,
              storage: t("settingsMarkdownFiles"),
              state: overview?.markdownState,
            },
          ] as const
        ).map((item) => (
          <article className="settings-storage-tile" key={item.title}>
            <item.icon aria-hidden="true" />
            <div>
              <h3>{overviewCopy(t(item.title), placeholder)}</h3>
              <p>{overviewCopy(t(item.why), placeholder)}</p>
              <dl className="settings-definition-list">
                <div>
                  <dt>{overviewCopy(t("settingsStorageType"), placeholder)}</dt>
                  <dd>
                    <span>{overviewCopy(item.storage, placeholder)}</span>
                    <OverviewStatus
                      state={item.state ?? "unknown"}
                      loading={loading || placeholder}
                    />
                  </dd>
                </div>
              </dl>
            </div>
          </article>
        ))}
      </div>
      <p className="settings-storage-note">
        <InfoIcon aria-hidden="true" />
        {overviewCopy(t("settingsStorageManaged"), placeholder)}
      </p>
    </SettingsSection>
  );
}

/** Shares the retrieval layout while the overview statuses are loading. */
export function SettingsRetrieval({
  overview,
  loading,
  placeholder,
}: OverviewSectionProps) {
  const { t } = useTranslation(undefined, { useSuspense: false });
  return (
    <SettingsSection
      id="retrieval"
      title={t("retrieval")}
      detail={t("retrievalWhy")}
      icon={SearchIcon}
      placeholder={placeholder}
    >
      <div className="settings-retrieval-grid">
        <div className="settings-detail-row">
          <SearchIcon className="settings-row-icon" aria-hidden="true" />
          <div>
            <h3>{overviewCopy(t("keyword"), placeholder)}</h3>
            <p>{overviewCopy(t("settingsKeywordWhy"), placeholder)}</p>
          </div>
          <OverviewStatus
            state={overview?.databaseState ?? "unknown"}
            loading={loading || placeholder}
          />
        </div>
        <div className="settings-detail-row">
          <NetworkIcon className="settings-row-icon" aria-hidden="true" />
          <div>
            <h3>{overviewCopy(t("semantic"), placeholder)}</h3>
            <p>{overviewCopy(t("settingsSemanticWhy"), placeholder)}</p>
          </div>
          <OverviewStatus
            state={overview?.semanticState ?? "unknown"}
            loading={loading || placeholder}
          />
          <a
            className="settings-text-link"
            href={placeholder ? undefined : "#inference"}
          >
            {overviewCopy(t("settingsConfigureSearchModel"), placeholder)}{" "}
            <ChevronRightIcon aria-hidden="true" />
          </a>
        </div>
        <div className="settings-detail-row">
          <FileTextIcon className="settings-row-icon" aria-hidden="true" />
          <div>
            <h3>{overviewCopy(t("index"), placeholder)}</h3>
            <p>
              {overview?.totalCount !== null &&
              overview?.totalCount !== undefined
                ? t("settingsIndexCoverage", {
                    indexed: overview.indexedCount,
                    total: overview.totalCount,
                  })
                : overviewCopy(t("settingsIndexWhy"), placeholder)}
            </p>
          </div>
          <OverviewStatus
            state={overview?.indexState ?? "unknown"}
            loading={loading || placeholder}
          />
        </div>
      </div>
    </SettingsSection>
  );
}
