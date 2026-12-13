import {
  ChevronDownIcon,
  InfoIcon,
  PlugIcon,
  FileTextIcon,
  FolderIcon,
  MessageSquareTextIcon,
  RotateCcwIcon,
} from "lucide-react";
import { useTranslation } from "react-i18next";
import { useReviewSummary } from "@/features/reviews/summary-context";

const tips = [
  [FolderIcon, "homeTipTopic", "homeTipTopicHint"],
  [MessageSquareTextIcon, "homeTipContext", "homeTipContextHint"],
  [FileTextIcon, "homeTipDocument", "homeTipDocumentHint"],
  [RotateCcwIcon, "homeTipRecall", "homeTipRecallHint"],
] as const;

export function HomeGuide() {
  const { t } = useTranslation();
  const { summary } = useReviewSummary();
  return (
    <aside className="review-guide">
      <details
        key={summary?.openCount ? "busy" : "empty"}
        open={!summary?.openCount}
      >
        <summary>
          <InfoIcon aria-hidden="true" />
          {t("homeTipsTitle")}
          <ChevronDownIcon aria-hidden="true" />
        </summary>
        <ol className="home-guide-tips">
          {tips.map(([Icon, title, description]) => (
            <li className="home-about-row" key={title}>
              <Icon aria-hidden="true" />
              <div>
                <h3>{t(title)}</h3>
                <p>{t(description)}</p>
              </div>
            </li>
          ))}
        </ol>
      </details>
      <details className="home-mcp-guide">
        <summary>
          <PlugIcon aria-hidden="true" />
          {t("homeMcpTitle")}
          <ChevronDownIcon aria-hidden="true" />
        </summary>
        <div className="home-mcp-content">
          <p>{t("homeMcpHint")}</p>
          <dl>
            <div>
              <dt>{t("homeMcpEndpointLabel")}</dt>
              <dd>
                <code>{t("homeMcpEndpointValue")}</code>
              </dd>
            </div>
            <div>
              <dt>{t("homeMcpHeaderLabel")}</dt>
              <dd>
                <code>X-ContextDepot-Key</code>
                <span>{t("homeMcpKeyValue")}</span>
              </dd>
            </div>
          </dl>
          <p className="home-mcp-access">{t("homeMcpAccessHint")}</p>
        </div>
      </details>
    </aside>
  );
}
