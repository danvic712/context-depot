import { LayoutGroup } from "@/components/layout/LayoutGroup";
import { useEffect, useRef, useState } from "react";
import { LinkIcon, ExternalLinkIcon, ChevronDownIcon } from "lucide-react";
import { useLocation } from "react-router";
import { useTranslation } from "react-i18next";
import { useAppContext } from "@/hooks/use-app-context";
import { useSettingsNavigationMotion } from "@/features/settings/use-settings-navigation-motion";
import { Button } from "@/components/ui/button";
import {
  Collapsible,
  CollapsibleTrigger,
  CollapsibleContent,
} from "@/components/ui/collapsible";
import { PageHeader } from "@/components/content/PageHeader";
import { AccessKeySettings } from "@/features/settings/AccessKeySettings";
import { AboutSettings } from "@/features/settings/AboutSettings";
import { InferenceSettings } from "@/features/settings/InferenceSettings";
import { TelemetrySettings } from "@/features/settings/TelemetrySettings";
import { ActivityRecordsSettings } from "@/features/settings/ActivityRecordsSettings";
import { SessionMemorySettings } from "@/features/settings/SessionMemorySettings";
import { SettingsResourceState } from "@/features/settings/SettingsResourceState";
import { CopySetting } from "@/features/settings/CopySetting";
import { LanguageOptions } from "@/features/settings/LanguageOptions";
import { ThemeOptions } from "@/features/settings/ThemeOptions";
import { SettingsAppearance } from "@/features/settings/SettingsAppearance";
import {
  SettingsStorage,
  SettingsRetrieval,
} from "@/features/settings/SettingsOverviewSections";
import { SettingsLayout } from "@/features/settings/SettingsLayout";
import { settingsSections } from "@/features/settings/settings-sections";
import { getSettingsOverview } from "@/features/settings/settings-api";
import { getApplicationMeta } from "@/lib/meta-api";
import { useRequestResource } from "@/hooks/use-request-resource";
import { useSettingsResource } from "@/features/settings/use-settings-resource";
import { SettingsSection } from "./SettingsSection";

export function Settings() {
  const { theme, language, appearancePending, onTheme, onLanguage } =
    useAppContext();
  const { t } = useTranslation();
  const { hash: routeHash } = useLocation();
  const resource = useSettingsResource(getSettingsOverview, true);
  const meta = useRequestResource("application-meta", 0, getApplicationMeta);
  const [active, setActive] = useState("appearance");
  const navRef = useRef<HTMLElement>(null);
  useSettingsNavigationMotion(navRef, active);
  const overview = resource.data;
  const overviewPending = !overview && resource.pending && !resource.error;
  const endpoint = overview
    ? new URL(overview.mcpPath, window.location.href).href
    : undefined;
  useEffect(() => {
    const update = () => {
      if (
        window.scrollY > 0 &&
        window.scrollY + window.innerHeight >=
          document.documentElement.scrollHeight - 2
      ) {
        setActive("about");
        return;
      }
      const nav = document.querySelector(".section-nav");
      const offset = window.matchMedia("(max-width: 1000px)").matches
        ? (nav?.getBoundingClientRect().bottom ?? 144) + 24
        : 120;
      let next: string = "appearance";
      for (const [id] of settingsSections) {
        if (
          (document.getElementById(id)?.getBoundingClientRect().top ??
            Infinity) <=
          offset + 1
        )
          next = id;
      }
      setActive(next);
    };
    const stack = document.querySelector(".settings-stack");
    const readTarget = () => {
      const hash = window.location.hash.slice(1);
      return settingsSections.find(([id]) => id === hash)?.[0];
    };
    let target = readTarget();
    const layoutChanged = () => {
      if (target) {
        document.getElementById(target)?.scrollIntoView();
        if (!stack?.querySelector(".settings-loading")) target = undefined;
      }
      update();
    };
    const cancelRestore = () => {
      target = undefined;
    };
    // Router links scroll on navigation; repeat after async settings shift the
    // stack. Native section anchors can change the target during that restore.
    const onHashChange = () => {
      target = readTarget();
      layoutChanged();
    };
    const frame = requestAnimationFrame(layoutChanged);
    const observer = new ResizeObserver(layoutChanged);
    if (stack) observer.observe(stack);
    window.addEventListener("hashchange", onHashChange);
    window.addEventListener("scroll", update, { passive: true });
    window.addEventListener("resize", update);
    window.addEventListener("wheel", cancelRestore, { passive: true });
    window.addEventListener("touchstart", cancelRestore, { passive: true });
    window.addEventListener("keydown", cancelRestore);
    return () => {
      cancelAnimationFrame(frame);
      observer.disconnect();
      window.removeEventListener("hashchange", onHashChange);
      window.removeEventListener("scroll", update);
      window.removeEventListener("resize", update);
      window.removeEventListener("wheel", cancelRestore);
      window.removeEventListener("touchstart", cancelRestore);
      window.removeEventListener("keydown", cancelRestore);
    };
  }, [routeHash]);
  useEffect(() => {
    const nav = document.querySelector<HTMLElement>(".section-nav");
    const revealActive = () => {
      const link = nav?.querySelector<HTMLElement>("[aria-current]");
      if (nav && link && nav.scrollWidth > nav.clientWidth)
        nav.scrollTo({
          left: link.offsetLeft - (nav.clientWidth - link.offsetWidth) / 2,
          behavior: "instant",
        });
    };
    revealActive();
    window.addEventListener("resize", revealActive);
    return () => window.removeEventListener("resize", revealActive);
  }, [active]);
  return (
    <SettingsLayout
      heading={
        <PageHeader title={t("settingsTitle")} description={t("settingsSub")} />
      }
      navigation={{ ref: navRef, active, onSelect: setActive }}
    >
      <SettingsAppearance
        controls={{
          theme: (
            <ThemeOptions
              value={theme}
              pending={appearancePending}
              onChange={onTheme}
            />
          ),
          language: (
            <LanguageOptions
              value={language}
              pending={appearancePending}
              onChange={onLanguage}
            />
          ),
          pending: appearancePending,
        }}
      />
      <SettingsStorage
        overview={overview}
        loading={overviewPending}
        feedback={
          <SettingsResourceState
            resource={resource}
            onRetry={resource.refresh}
            placeholder={null}
          />
        }
      />
      <SettingsRetrieval overview={overview} loading={overviewPending} />
      <InferenceSettings onChanged={resource.refresh} />
      <SessionMemorySettings />
      <ActivityRecordsSettings />
      <TelemetrySettings />
      <AccessKeySettings />
      <SettingsSection
        id="connections"
        title={t("connections")}
        detail={t("connectionsWhy")}
        icon={LinkIcon}
      >
        <LayoutGroup className="settings-connections-grid">
          <LayoutGroup>
            <h3>{t("endpoint")}</h3>
            {endpoint ? (
              <LayoutGroup className="settings-endpoint">
                <code>{endpoint}</code>
                <CopySetting
                  value={endpoint}
                  label={t("settingsCopyEndpoint")}
                />
              </LayoutGroup>
            ) : (
              <p>{t("addressMissing")}</p>
            )}
            <p>{t("settingsConnectAddress")}</p>
            <p className="settings-inline-note">
              {t("settingsHeaderName")} <code>X-ContextDepot-Key</code>
            </p>
            {endpoint && (
              <Collapsible className="settings-connection-example">
                <CollapsibleTrigger asChild>
                  <Button
                    type="button"
                    variant="ghost"
                    size="sm"
                    className="settings-disclosure-trigger"
                  >
                    {t("settingsConnectionExample")}
                    <ChevronDownIcon
                      data-icon="inline-end"
                      aria-hidden="true"
                    />
                  </Button>
                </CollapsibleTrigger>
                <CollapsibleContent>
                  <p>{t("settingsConnectionReplace")}</p>
                  <pre>
                    {JSON.stringify(
                      {
                        mcpServers: {
                          "context-depot": {
                            url: endpoint,
                            headers: { "X-ContextDepot-Key": "<access-key>" },
                          },
                        },
                      },
                      null,
                      2,
                    )}
                  </pre>
                </CollapsibleContent>
              </Collapsible>
            )}
          </LayoutGroup>
          <Collapsible className="settings-connection-help">
            <CollapsibleTrigger asChild>
              <Button
                type="button"
                variant="ghost"
                size="sm"
                className="settings-disclosure-trigger"
              >
                {t("help")}
                <ChevronDownIcon data-icon="inline-end" aria-hidden="true" />
              </Button>
            </CollapsibleTrigger>
            <a
              className="settings-integration-guide"
              href="https://github.com/danvic712/context-depot#3-connect-your-agent"
              target="_blank"
              rel="noreferrer"
            >
              {t("settingsIntegrationGuide")}{" "}
              <ExternalLinkIcon size={13} aria-hidden="true" />
            </a>
            <CollapsibleContent className="basis-full">
              <p>{t("settingsConnectHelp")}</p>
            </CollapsibleContent>
          </Collapsible>
        </LayoutGroup>
      </SettingsSection>
      <AboutSettings
        version={meta.data?.version}
        versionPending={meta.pending}
        versionFailed={!!meta.error}
      />
    </SettingsLayout>
  );
}
