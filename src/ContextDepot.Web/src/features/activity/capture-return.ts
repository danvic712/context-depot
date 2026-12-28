import { createContext } from "react";

/** The turns endpoint verifies membership and resolves the current page of the original turn. */
export type RoundPosition = {
  size: number;
  page: number;
  row?: number;
  lastTurnAt?: string;
  source?: string;
};
export const ReviewOrigin = createContext<RoundPosition | undefined>(undefined);
export const ReviewNotice = createContext<
  (notice: "qBasisChanged" | "qLost" | undefined) => void
>(() => {});

// Never put a locator, candidate text or evidence into navigation history.
let source:
  | {
      key: string;
      turn: string;
      until: number;
      index: number;
      scroll: number;
      position?: RoundPosition;
    }
  | undefined;
/** Keep one short-lived return position in memory. */
export function saveActivityReturn(
  key: string,
  turn: string,
  index: number,
  until: number,
  position?: RoundPosition,
) {
  source = { key, turn, index, until, position, scroll: window.scrollY };
}
/** An expired destination can still navigate back to the original list. */
export function hasActivityReturn(key: unknown) {
  return !!source && source.key === key;
}
/** A restored drawer still requests live authorization from its normal endpoint. */
export function activityReturn(key: unknown) {
  if (source && source.key === key && Date.now() < source.until) return source;
}
/** Drop the transient position when the originating drawer closes. */
export function clearActivityReturn(key: string) {
  if (source?.key === key) source = undefined;
}
