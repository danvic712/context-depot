import { createContext, useContext } from "react";
import type { RequestFailure } from "@/lib/request-failure";
import type { ReviewSummary } from "./contracts";
export const Summary = createContext<{
  summary?: ReviewSummary;
  failure?: RequestFailure;
  pending: boolean;
  refresh: () => void;
}>({ pending: true, refresh: () => {} });
/** Access the shared authorized counts and trigger a fresh read after mutations. */
export const useReviewSummary = () => useContext(Summary);
