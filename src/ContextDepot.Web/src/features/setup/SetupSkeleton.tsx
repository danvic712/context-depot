import { useTranslation } from "react-i18next";
import { HeaderSkeleton } from "@/components/layout/Header";
import { Field, FieldDescription, FieldLabel } from "@/components/ui/field";
import { Skeleton } from "@/components/ui/skeleton";
import "@/styles/setup.css";

export function SetupSkeleton() {
  const { t, ready } = useTranslation(undefined, { useSuspense: false });
  return (
    <div className="setup-frame frame startup-loading" aria-busy="true">
      <HeaderSkeleton setup />
      <main
        className="page setup-main"
        role="status"
        aria-label="Loading / 加载中"
      >
        <div className="setup-layout" data-step="workspace" aria-hidden="true">
          <aside className="setup-sidebar">
            <div className="setup-introduction">
              <Skeleton className="mb-3 h-3 w-20" />
              <Skeleton className="mb-3 h-8 w-4/5" />
              <Skeleton className="h-4 w-full" />
              <Skeleton className="mt-2 h-4 w-3/4" />
            </div>
            <ol className="setup-steps">
              {Array.from({ length: 4 }, (_, index) => (
                <li key={index}>
                  <div className="setup-step-placeholder">
                    <Skeleton className="size-7 shrink-0 rounded-full" />
                    <div className="w-full min-w-0 flex-1">
                      <Skeleton className="h-4 w-full max-w-20" />
                      <Skeleton className="setup-step-placeholder-detail mt-1 h-3 w-full" />
                    </div>
                  </div>
                </li>
              ))}
            </ol>
            <div className="setup-resume">
              <Skeleton className="size-4 shrink-0" />
              <div className="min-w-0 flex-1">
                <Skeleton className="h-3 w-full" />
                <Skeleton className="mt-2 h-3 w-4/5" />
              </div>
            </div>
          </aside>
          <div className="setup-content">
            <header className="setup-page-heading">
              <Skeleton className="setup-heading-icon" />
              <div className="setup-heading-copy w-full">
                <div className="setup-heading-meta">
                  <p className="setup-eyebrow setup-text-placeholder">
                    {ready
                      ? t("setupStepCount", { current: 1, total: 4 })
                      : "\u00a0"}
                  </p>
                </div>
                <h1 className="setup-text-placeholder">
                  {ready ? t("setupWorkspaceTitle") : "\u00a0"}
                </h1>
                <p
                  className="setup-text-placeholder"
                  data-cold-copy={ready ? undefined : "description"}
                >
                  {ready ? t("setupWorkspaceWhy") : "\u00a0"}
                </p>
              </div>
            </header>
            <section className="setup-workspace-form">
              {(
                [
                  ["spaceNameLabel", "setupSpaceNameHint"],
                  ["setupSpacePathLabel", "setupSpacePathHint"],
                ] as const
              ).map(([label, hint]) => (
                <Field key={label}>
                  <FieldLabel className="setup-text-placeholder">
                    {ready ? t(label) : "\u00a0"}
                  </FieldLabel>
                  <Skeleton className="setup-input-placeholder w-full" />
                  <FieldDescription
                    className="setup-text-placeholder"
                    data-cold-copy={ready ? undefined : "hint"}
                  >
                    {ready ? t(hint) : "\u00a0"}
                  </FieldDescription>
                </Field>
              ))}
              <Field className="setup-workspace-description">
                <FieldLabel>
                  <Skeleton as="span" className="block h-4 w-24" />
                </FieldLabel>
                <Skeleton className="h-24 w-full" />
              </Field>
              <footer className="setup-actions setup-workspace-actions">
                <p
                  className="setup-text-placeholder"
                  data-cold-copy={ready ? undefined : "footer"}
                >
                  {ready ? t("setupWorkspaceNext") : "\u00a0"}
                </p>
                <Skeleton as="span" className="setup-action-placeholder" />
              </footer>
            </section>
          </div>
        </div>
      </main>
    </div>
  );
}
