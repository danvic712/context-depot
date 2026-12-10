import { useEffect, useLayoutEffect, useRef } from "react";

/**
 * Calls `onChange` when the viewer's local calendar day changes: at midnight, or when a
 * hidden or sleeping page becomes visible on a later day. The day is checked on the device's clock.
 */
export function useCalendarDayChange(onChange: () => void) {
  const changed = useRef(onChange);
  useLayoutEffect(() => {
    changed.current = onChange;
  }, [onChange]);

  useEffect(() => {
    let observedDay = new Date().toDateString();
    let timer: number | undefined;

    function checkDay() {
      window.clearTimeout(timer);
      const now = new Date();
      const day = now.toDateString();
      if (day !== observedDay) {
        observedDay = day;
        changed.current();
      }
      const midnight = new Date(now);
      midnight.setHours(24, 0, 0, 0);
      timer = window.setTimeout(checkDay, midnight.getTime() - now.getTime());
    }

    function checkWhenVisible() {
      if (document.visibilityState === "visible") checkDay();
    }

    checkDay();
    document.addEventListener("visibilitychange", checkWhenVisible);
    window.addEventListener("focus", checkDay);
    window.addEventListener("pageshow", checkDay);
    return () => {
      window.clearTimeout(timer);
      document.removeEventListener("visibilitychange", checkWhenVisible);
      window.removeEventListener("focus", checkDay);
      window.removeEventListener("pageshow", checkDay);
    };
  }, []);
}
