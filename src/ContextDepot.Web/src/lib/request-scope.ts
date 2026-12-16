import { useEffect, useRef } from "react";
import { isAxiosError } from "axios";
import { toast } from "sonner";

/** Settled outcome of one request started through useRequestScope. */
export type RequestOutcome<T> =
  | { status: "done"; value: T }
  | { status: "cancelled" }
  | { status: "gone" }
  | { status: "conflict" }
  | { status: "failed" };

/** Maps a request error to the shared dialog outcomes: 404 means the target is gone, 409 means it changed. */
export function classifyRequestError(
  error: unknown,
): "gone" | "conflict" | "failed" {
  if (!isAxiosError(error)) return "failed";
  if (error.response?.status === 404) return "gone";
  if (error.response?.status === 409) return "conflict";
  return "failed";
}

/**
 * Runs a dialog's requests with one abort and stale-target policy.
 * Starting a request cancels the previous one, and unmounting cancels the current one,
 * so a late response never updates a dialog that has moved on.
 * A missing target shows goneMessage and calls onGone, which closes the dialog and refreshes its parent.
 */
export function useRequestScope({
  goneMessage,
  onGone,
}: {
  goneMessage: string;
  onGone: () => void;
}) {
  const current = useRef<AbortController>(null);
  useEffect(() => () => current.current?.abort(), []);
  return {
    cancel() {
      current.current?.abort();
    },
    async run<T>(
      action: (signal: AbortSignal) => Promise<T>,
    ): Promise<RequestOutcome<T>> {
      current.current?.abort();
      const controller = new AbortController();
      current.current = controller;
      try {
        const value = await action(controller.signal);
        return controller.signal.aborted
          ? { status: "cancelled" }
          : { status: "done", value };
      } catch (error) {
        if (controller.signal.aborted) return { status: "cancelled" };
        const kind = classifyRequestError(error);
        if (kind === "gone") {
          toast.info(goneMessage);
          onGone();
        }
        return { status: kind };
      }
    },
  };
}
