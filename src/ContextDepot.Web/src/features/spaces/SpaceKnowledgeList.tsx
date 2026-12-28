import { KnowledgeOpenLink } from "@/features/knowledge/KnowledgeOpenLink";
import {
  RovingFocusGroup,
  RovingFocusGroupItem,
} from "@radix-ui/react-roving-focus";
import { ChevronRightIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { type KnowledgeSummary } from "@/features/knowledge/knowledge-models";
import {
  knowledgeTypes,
  knowledgeKindLabels,
} from "@/features/knowledge/knowledge-types";
import { knowledgeKey } from "@/features/knowledge/knowledge-models";

export function SpaceKnowledgeList({
  items,
  layout = "list",
  getHref,
  getState,
}: {
  items: KnowledgeSummary[];
  layout?: "list" | "cards";
  getHref: (item: KnowledgeSummary) => string;
  getState: (item: KnowledgeSummary) => unknown;
}) {
  const { t, i18n } = useTranslation();
  const displayDate = new Intl.DateTimeFormat(i18n.resolvedLanguage, {
    dateStyle: "medium",
  });
  const fullDate = new Intl.DateTimeFormat(i18n.resolvedLanguage, {
    dateStyle: "full",
    timeStyle: "short",
  });
  return (
    <RovingFocusGroup
      asChild
      orientation={layout === "list" ? "vertical" : undefined}
      preventScrollOnEntryFocus
    >
      <ul className="space-knowledge-list" data-layout={layout}>
        {items.map((item) => {
          const key = knowledgeKey(item);
          const Icon = knowledgeTypes[item.type].icon;
          const date = new Date(item.updatedAt);
          return (
            <li key={key}>
              <RovingFocusGroupItem asChild tabStopId={key}>
                <KnowledgeOpenLink
                  item={{
                    type: item.type,
                    id: item.id,
                    title: item.title,
                    spaceId: item.workspace.id,
                  }}
                  className="space-knowledge-row"
                  data-key={key}
                  data-type={item.type}
                  to={getHref(item)}
                  state={getState(item)}
                  preventScrollReset
                >
                  <span className="space-knowledge-icon">
                    <Icon aria-hidden="true" />
                  </span>
                  <span className="space-knowledge-title" title={item.title}>
                    {item.title}
                  </span>
                  <span className="space-knowledge-type">
                    <span>{t(knowledgeTypes[item.type].label)}</span>
                    {item.kind && (
                      <span>{t(knowledgeKindLabels[item.kind])}</span>
                    )}
                    {item.indexStatus && item.indexStatus !== "indexed" && (
                      <span className="space-knowledge-state">
                        {t(
                          item.indexStatus === "pending"
                            ? "homeIndexPending"
                            : "homeIndexFailed",
                        )}
                      </span>
                    )}
                  </span>
                  <time
                    className="space-knowledge-date"
                    dateTime={item.updatedAt}
                    title={fullDate.format(date)}
                  >
                    {displayDate.format(date)}
                  </time>
                  <ChevronRightIcon
                    className="space-knowledge-arrow"
                    aria-hidden="true"
                  />
                </KnowledgeOpenLink>
              </RovingFocusGroupItem>
            </li>
          );
        })}
      </ul>
    </RovingFocusGroup>
  );
}
