import { useEffect, useState } from "react";

/**
 * Tracks a pending destination and keeps it visible only after it has stayed pending for
 * `delayMs`, so quick navigations never flash a loading state. Clearing the pending value
 * clears the visible one on the next tick; callers compare the two to tell whether a
 * navigation is still the one being shown.
 */
export function useDelayedDestination<T>(
  pending: T | undefined,
  delayMs: number,
): T | undefined {
  const [visible, setVisible] = useState<T>();
  useEffect(() => {
    if (visible === pending) return;
    const timer = window.setTimeout(
      () => setVisible(pending),
      pending ? delayMs : 0,
    );
    return () => window.clearTimeout(timer);
  }, [pending, visible, delayMs]);
  return visible;
}
