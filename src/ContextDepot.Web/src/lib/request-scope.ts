import { useEffect, useRef } from "react";
import { isAxiosError } from "axios";
import { toast } from "sonner";

/** Settled outcome of one request started through useRequestScope. */
export type RequestOutcome<T> =
  | { status: "done"; value: T }
  | { status: "cancelled" }
  | { status: "gone" }
  | { status: "conflict"; code?: string }
  | { status: "failed"; reason: "forbidden" | "unavailable" | "unknown" };

/** Maps a request error to the shared dialog outcomes: 404 means the target is gone, 409 means it changed. */
export function classifyRequestError(
  error: unknown,
): "gone" | "conflict" | "failed" {
  if (!isAxiosError(error)) return "failed";
  if (error.response?.status === 404) return "gone";
  if (error.response?.status === 409) return "conflict";
  return "failed";
}

/** Transport failures cannot establish whether a destructive request committed. */
export function requestFailureReason(error: unknown) {
  const status = isAxiosError(error) ? error.response?.status : undefined;
  if (status === 401 || status === 403) return "forbidden";
  if (!status || [408, 502, 504].includes(status)) return "unknown";
  return "unavailable";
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
  goneMessage?: string;
  onGone: (code?: string) => void;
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
        const code =
          isAxiosError(error) && typeof error.response?.data?.code === "string"
            ? error.response.data.code
            : undefined;
        if (kind === "conflict") return { status: kind, code };
        if (kind === "gone") {
          if (goneMessage) toast.info(goneMessage);
          onGone(code);
        }
        if (kind === "failed")
          return { status: kind, reason: requestFailureReason(error) };
        return { status: kind };
      }
    },
  };
}
