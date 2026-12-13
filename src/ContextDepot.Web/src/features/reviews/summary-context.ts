import { createContext, useContext } from "react";
import type { ReviewSummary } from "./contracts";
export const Summary = createContext<{
  summary?: ReviewSummary;
  failed: boolean;
  refresh: () => void;
}>({ failed: false, refresh: () => {} });
/** Access the shared authorized counts and trigger a fresh read after mutations. */
export const useReviewSummary = () => useContext(Summary);
