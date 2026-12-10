import type { ReactNode, Ref } from "react";
import { ChevronRightIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { settingsSections } from "./settings-sections";
import "@/styles/settings.css";

/** Shares the page grid and exact navigation slots; without navigation the slots are inert. */
export function SettingsLayout({
  heading,
  navigation,
  children,
}: {
  heading: ReactNode;
  navigation?: {
    ref: Ref<HTMLElement>;
    active: string;
    onSelect: (id: string) => void;
  };
  children: ReactNode;
}) {
  const { t } = useTranslation(undefined, { useSuspense: false });
  return (
    <section
      className="settings settings-layout"
      aria-hidden={navigation ? undefined : true}
      inert={navigation ? undefined : true}
      data-settings-placeholder={navigation ? undefined : true}
    >
      {heading}
      <aside className="settings-sidebar">
        <nav
          ref={navigation?.ref}
          className="section-nav"
          aria-label={t("settings")}
        >
          {navigation && (
            <span className="settings-nav-indicator" aria-hidden="true" />
          )}
          {settingsSections.map(([id, label, Icon]) => {
            const contents = (
              <>
                <Icon aria-hidden="true" />
                <span
                  className={
                    navigation ? undefined : "settings-placeholder-text"
                  }
                >
                  {t(label)}
                </span>
                <ChevronRightIcon
                  className="settings-nav-chevron"
                  aria-hidden="true"
                />
              </>
            );
            return navigation ? (
              <a
                className="settings-nav-item"
                key={id}
                href={`#${id}`}
                data-navigation-item={id}
                aria-current={navigation.active === id ? "location" : undefined}
                onClick={() => navigation.onSelect(id)}
              >
                {contents}
              </a>
            ) : (
              <span className="settings-nav-item" key={id} data-placeholder>
                {contents}
              </span>
            );
          })}
        </nav>
      </aside>
      <section className="settings-stack">{children}</section>
    </section>
  );
}
