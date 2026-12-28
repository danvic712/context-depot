import { useCallback, useEffect, useSyncExternalStore } from "react";

/** Check the original deadline on mount and resume, including delayed session expansion. */
export function useExpiry(deadline: number | undefined, onLost: () => void) {
  const subscribe = useCallback(
    (notify: () => void) => {
      if (deadline === undefined) return () => {};
      const timer = setTimeout(notify, Math.max(0, deadline - Date.now()));
      document.addEventListener("visibilitychange", notify);
      return () => {
        clearTimeout(timer);
        document.removeEventListener("visibilitychange", notify);
      };
    },
    [deadline],
  );
  const expired = useSyncExternalStore(
    subscribe,
    () => deadline !== undefined && Date.now() >= deadline,
    () => true,
  );
  useEffect(() => {
    if (expired) onLost();
  }, [expired, onLost]);
  return expired;
}
