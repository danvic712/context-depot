import { useMemo } from "react";
import { getKnowledge, getWorkspaces, getWorkspaceKnowledge } from "./home-api";
import { useResourceCollection } from "./use-resource-collection";

export function useHomeCollections(requestedScope: string | null) {
  const spaces = useResourceCollection(getWorkspaces);
  const knowledge = useResourceCollection(getKnowledge);
  const spaceItems = spaces.data?.items ?? [];
  const selected = spaceItems.find((space) => space.path === requestedScope);
  const scope = selected?.path;
  const loadScoped = useMemo(
    () =>
      scope
        ? (signal: AbortSignal) => getWorkspaceKnowledge(scope, signal)
        : null,
    [scope],
  );
  const scoped = useResourceCollection(loadScoped, scope);
  const collection = scope ? scoped : knowledge;
  const spacesPending = !spaces.data && spaces.pending;
  const resolvingScope = !!requestedScope && spacesPending;

  return {
    spaces,
    spaceItems,
    selected,
    spacesPending,
    spacesEmpty: spaces.data?.items.length === 0 && !spaces.error,
    heroPending: !knowledge.data && knowledge.pending,
    globallyEmpty: knowledge.data?.items.length === 0 && !knowledge.error,
    resolvingScope,
    collection,
    knowledgePending:
      resolvingScope ||
      (!collection.data && collection.pending && !collection.error),
    items: collection.data?.items ?? [],
  };
}
