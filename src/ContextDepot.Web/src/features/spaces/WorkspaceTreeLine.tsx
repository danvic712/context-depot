import { LayoutGroup } from "@/components/layout/LayoutGroup";
import type { CSSProperties, ReactNode } from "react";

export const maximumVisualDepth = 3;

/** Apply the same bounded indentation to loading and interactive branches. */
export function WorkspaceTreeItem({
  depth,
  placeholder,
  children,
}: {
  depth: number;
  placeholder?: boolean;
  children: ReactNode;
}) {
  return (
    <li
      className="workspace-list-entry workspace-tree-entry"
      style={
        {
          "--workspace-depth": Math.min(depth, maximumVisualDepth),
        } as CSSProperties
      }
      aria-hidden={placeholder}
      inert={placeholder}
    >
      {children}
    </li>
  );
}

/** Shared connector geometry for one tree level. */
export function WorkspaceTreeLine({
  depth,
  children,
}: {
  depth: number;
  children: ReactNode;
}) {
  return (
    <LayoutGroup
      className="workspace-tree-line"
      data-nested={depth > 0 || undefined}
      data-connected={(depth > 0 && depth <= maximumVisualDepth) || undefined}
    >
      {children}
    </LayoutGroup>
  );
}
