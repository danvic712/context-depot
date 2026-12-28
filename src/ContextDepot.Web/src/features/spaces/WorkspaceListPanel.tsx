import { LayoutGroup } from "@/components/layout/LayoutGroup";
import type { ComponentProps } from "react";

/** Shared scroll container for the directory and its loading rows. */
export function WorkspaceListPanel(
  props: Omit<ComponentProps<typeof LayoutGroup>, "className">,
) {
  return <LayoutGroup className="workspace-list-panel" {...props} />;
}
