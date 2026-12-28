import type { ComponentProps } from "react";

/**
 * Group related layout slots without adding a landmark or a focus target.
 * Use when a responsive grid or flex wrapper has no heading or control semantics.
 */
export function LayoutGroup(props: ComponentProps<"div">) {
  return <div {...props} />;
}
