import { LayoutGroup } from "@/components/layout/LayoutGroup";
import { useLoadingLabels } from "@/hooks/use-loading-labels";
import {
  ArrowDownWideNarrowIcon,
  ChevronDownIcon,
  SlidersHorizontalIcon,
  XIcon,
} from "lucide-react";
import { Button } from "@/components/ui/button";
import { Badge } from "@/components/ui/badge";
import { Field } from "@/components/ui/field";
import { Skeleton } from "@/components/ui/skeleton";
import {
  defaultDirectoryFilters,
  type DirectoryFilters,
} from "./directory-query";
import { WorkspaceSortOrder } from "./directory-enums";
import { useDirectoryFilterLabels } from "./use-directory-filter-labels";

/** Reserve the directory toolbar and active chips without loading the date picker. */
export function SpaceDirectoryFiltersSkeleton({
  filters = defaultDirectoryFilters,
}: {
  filters?: DirectoryFilters;
}) {
  const { t } = useLoadingLabels();
  const { keyword, content, updated } = useDirectoryFilterLabels(filters);
  const chips = [keyword, content, updated].filter(Boolean);
  const count = Number(!!content) + Number(!!updated);
  const sortLabel = {
    [WorkspaceSortOrder.Activity]: "spacesSortUpdated",
    [WorkspaceSortOrder.Name]: "spacesSortName",
    [WorkspaceSortOrder.Knowledge]: "spacesSortKnowledge",
  } as const;
  return (
    <LayoutGroup className="space-directory-filters" aria-hidden="true">
      <LayoutGroup className="space-directory-toolbar">
        <LayoutGroup className="space-directory-query-form">
          <Skeleton className="space-directory-input" />
        </LayoutGroup>
        <Field orientation="horizontal" className="space-directory-status-row">
          <LayoutGroup className="space-status-switch flex">
            {(
              [
                "spacesViewAll",
                "spacesViewPopulated",
                "spacesViewEmpty",
              ] as const
            ).map((label) => (
              <span
                data-slot="toggle-group-item"
                key={label}
                className="space-status-item-skeleton"
              >
                <Skeleton
                  as="span"
                  className="space-status-label text-transparent"
                >
                  {t(label)}
                </Skeleton>
              </span>
            ))}
          </LayoutGroup>
          <Button
            asChild
            variant="outline"
            className="space-sort-trigger space-directory-menu-trigger"
          >
            <span>
              <ArrowDownWideNarrowIcon data-icon="inline-start" />
              <Skeleton as="span" className="text-transparent">
                {t(sortLabel[filters.sort])}
              </Skeleton>
              <ChevronDownIcon
                className="space-filter-chevron"
                data-icon="inline-end"
              />
            </span>
          </Button>
        </Field>
        <Button
          asChild
          variant="outline"
          className="space-directory-menu-trigger space-filter-trigger"
        >
          <span>
            <SlidersHorizontalIcon data-icon="inline-start" />
            <Skeleton
              as="span"
              className="space-filter-label min-w-0 truncate text-transparent"
            >
              {t("spacesFilterConditions")}
            </Skeleton>
            {count > 0 && <Badge variant="secondary">{count}</Badge>}
            <ChevronDownIcon
              className="space-filter-chevron"
              data-icon="inline-end"
            />
          </span>
        </Button>
      </LayoutGroup>
      {chips.length > 0 && (
        <LayoutGroup className="space-filter-chips">
          {chips.map((label, index) => (
            <Badge key={index} variant="secondary">
              <Skeleton as="span" className="text-transparent">
                {label}
              </Skeleton>
              <XIcon aria-hidden="true" />
            </Badge>
          ))}
          <Button asChild variant="ghost">
            <span>
              <Skeleton as="span" className="text-transparent">
                {t("spacesResetFilters")}
              </Skeleton>
            </span>
          </Button>
        </LayoutGroup>
      )}
    </LayoutGroup>
  );
}
