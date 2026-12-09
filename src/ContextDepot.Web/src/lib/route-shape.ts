/** Knowledge reader routes outside a space, opened from search, home, or a link. */
export const standaloneReaderPath =
  /^\/knowledge\/(?:contexts\/[^/]+|documents\/[^/]+(?:\/link)?)$/;

/** Knowledge reader routes nested under a space, shown beside its directory. */
export const scopedReaderPath =
  /^\/spaces\/[^/]+\/(?:contexts\/[^/]+|documents\/[^/]+(?:\/link)?)$/;

/** The space directory and its space-scoped views (children, archived, knowledge). */
export const spacesPath = /^\/spaces(?:\/[^/]+(?:\/(?:children|archived))?)?$/;

/** A context or document is open in a space page's reader, whatever the enclosing route. */
export function isKnowledgeItemPath(pathname: string): boolean {
  return /\/(contexts|documents)\/[^/]+$/.test(pathname);
}
