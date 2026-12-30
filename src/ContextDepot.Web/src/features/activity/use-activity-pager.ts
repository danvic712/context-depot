import {
  useCallback,
  useEffect,
  useLayoutEffect,
  useRef,
  useState,
} from "react";
import { useRequestResource } from "@/hooks/use-request-resource";
import { paginationDefaults } from "@/lib/pagination";
import type { ActivityPage } from "./activity-api";
import type { ActivitySession } from "./activity-session";

/** Keep the last visible page independently of the requested page and size. */
export function useActivityPager<P extends ActivityPage<unknown>>(
  key: string,
  load: (page: number, pageSize: number, signal: AbortSignal) => Promise<P>,
  positions?: ActivitySession["positions"],
  searchAttempt = 0,
) {
  const [returnPosition] = useState(() => positions?.get(key));
  const [pageSize, setSize] = useState(
    returnPosition?.pageSize ?? paginationDefaults.pageSize,
  );
  const [target, setTarget] = useState(returnPosition?.page ?? 1);
  const [attempt, setAttempt] = useState(0);
  const [previous, setPrevious] = useState<P>();
  const [seenSearch, setSeenSearch] = useState(searchAttempt);
  const restoreScroll = useRef(returnPosition?.scrollTop);
  if (seenSearch !== searchAttempt) {
    setSeenSearch(searchAttempt);
    setAttempt((value) => value + 1);
    if (previous) {
      setTarget(previous.page);
      setSize(previous.pageSize);
    }
  }
  const query = `${key}:${pageSize}:${target}`;
  const fetchPage = useCallback(
    (signal: AbortSignal) => load(target, pageSize, signal),
    [load, target, pageSize],
  );
  const resource = useRequestResource(query, attempt, fetchPage);
  const current =
    resource.data?.page === target && resource.data.pageSize === pageSize
      ? resource.data
      : undefined;
  if (current && previous !== current) setPrevious(current);
  const shown = current ?? previous;

  const remember = useCallback(() => {
    if (!shown || !positions) return;
    positions.set(key, {
      page: shown.page,
      pageSize: shown.pageSize,
      scrollTop: window.scrollY,
    });
    if (positions.size > 80) {
      const oldest = positions.keys().next().value;
      if (oldest !== undefined) positions.delete(oldest);
    }
  }, [key, positions, shown]);
  useLayoutEffect(() => {
    if (!current || !positions) return;
    if (restoreScroll.current !== undefined) {
      window.scrollTo({ top: restoreScroll.current, behavior: "instant" });
      restoreScroll.current = undefined;
    }
    remember();
  }, [current, positions, remember]);
  useEffect(() => {
    if (!shown || !positions || restoreScroll.current !== undefined) return;
    window.addEventListener("scroll", remember, { passive: true });
    return () => window.removeEventListener("scroll", remember);
  }, [positions, remember, shown]);

  function go(next: number) {
    if (
      Number.isInteger(next) &&
      next >= 1 &&
      next <= paginationDefaults.maximumPage
    ) {
      restoreScroll.current = undefined;
      setTarget(next);
    }
  }
  function setPageSize(size: number) {
    if (size === pageSize || !paginationDefaults.pageSizes.includes(size))
      return;
    restoreScroll.current = undefined;
    setTarget(1);
    setSize(size);
  }
  return {
    shown,
    error: resource.error,
    loading: resource.pending,
    go,
    setPageSize,
    retry: () => setAttempt((value) => value + 1),
  };
}
