import type { ReactNode } from "react";
import { Skeleton } from "@/components/ui/skeleton";
import "@/styles/page-elements.css";

/** Renders a route title, supporting copy or metadata, and optional page actions. */
export function PageHeader({
  title,
  description,
  actions,
  children,
  focusable = false,
}: {
  title: string;
  description?: string;
  actions?: ReactNode;
  children?: ReactNode;
  focusable?: boolean;
}) {
  return (
    <header className="page-heading">
      <div className="page-heading-copy">
        <h1 tabIndex={focusable ? -1 : undefined}>{title}</h1>
        {description && <p>{description}</p>}
        {children}
      </div>
      {actions && <div className="page-heading-actions">{actions}</div>}
    </header>
  );
}

/** Reserves the shared heading geometry while a route loads. */
export function PageHeaderSkeleton({
  title,
  description,
  actions,
  children,
}: {
  title?: string;
  description?: string;
  actions?: ReactNode;
  children?: ReactNode;
}) {
  return (
    <div className="page-heading" aria-hidden="true">
      <div className="page-heading-copy">
        <div className="page-title-placeholder">
          <span className="invisible">{title || "\u00a0"}</span>
          <Skeleton as="span" className="page-title-skeleton" />
        </div>
        {children ?? (
          <p className="page-description-placeholder">
            <span className="invisible">{description || "\u00a0"}</span>
            <Skeleton as="span" className="page-description-skeleton" />
          </p>
        )}
      </div>
      {actions && <div className="page-heading-actions">{actions}</div>}
    </div>
  );
}
