import type { ReactNode } from "react";
import type { LucideIcon } from "lucide-react";

/** Renders an addressable settings card with a heading and description. */
export function SettingsSection({
  id,
  title,
  detail,
  icon: Icon,
  visual,
  placeholder,
  action,
  children,
}: {
  id: string;
  title: string;
  detail: string;
  icon?: LucideIcon;
  visual?: ReactNode;
  placeholder?: boolean;
  action?: ReactNode;
  children: ReactNode;
}) {
  return (
    <section
      className="settings-section"
      id={id}
      aria-labelledby={`${id}-title`}
      tabIndex={-1}
    >
      <div className="settings-section-header">
        {(visual || Icon) && (
          <span className="settings-section-icon">
            {visual ?? (Icon && <Icon aria-hidden="true" />)}
          </span>
        )}
        <div className="settings-section-heading">
          <h2 id={`${id}-title`}>
            {placeholder ? (
              <span className="settings-placeholder-text">{title}</span>
            ) : (
              title
            )}
          </h2>
          <p id={`${id}-description`}>
            {placeholder ? (
              <span className="settings-placeholder-text">{detail}</span>
            ) : (
              detail
            )}
          </p>
        </div>
        {action && <div className="settings-section-action">{action}</div>}
      </div>
      <div className="settings-section-content">{children}</div>
    </section>
  );
}
