import { createContext } from "react";

type ListPosition = { page: number; pageSize: number; scrollTop?: number };

/** Non-shareable view state, discarded with the application shell. */
export interface ActivitySession {
  positions: Map<string, ListPosition>;
  closeBackgrounds: Map<string, string>;
}

export const ActivitySessionContext = createContext<ActivitySession | null>(
  null,
);
