/** Document reader routes outside a space, opened from search, home, or a link. */
export const standaloneReaderPath =
  /^\/knowledge\/documents\/[^/]+(?:\/link)?$/;

/** Document reader routes nested under a space, shown beside its directory. */
export const scopedReaderPath =
  /^\/spaces\/[^/]+\/documents\/[^/]+(?:\/link)?$/;

/** The space directory and its space-scoped views (children, archived, knowledge). */
export const spacesPath = /^\/spaces(?:\/[^/]+(?:\/(?:children|archived))?)?$/;

/** A document is open in a space page's reader, whatever the enclosing route. */
export function isKnowledgeItemPath(pathname: string): boolean {
  return /\/documents\/[^/]+$/.test(pathname);
}
