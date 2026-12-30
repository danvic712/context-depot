import { projectFailure } from "./project-error";
import { useEffect, useState } from "react";
import { useRevalidator } from "react-router";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Textarea } from "@/components/ui/textarea";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from "@/components/ui/dialog";
import { httpRequest } from "@/lib/http-client";
import {
  responseRecord,
  responseText,
  responseDate,
} from "@/lib/response-values";

/** Load only on demand and retain the original timestamp for conditional saves. */
function parseProject(value: unknown) {
  const data = responseRecord(value);
  if (!Array.isArray(data.aliases)) throw new Error("Invalid aliases");
  return {
    aliases: data.aliases.map(responseText).join("\n"),
    description: data.description == null ? "" : responseText(data.description),
    updatedAt: responseDate(data.updatedAt),
  };
}

/** Edit aliases separately from the workspace path and local checkout mappings. */
export function ProjectAssociationDialog({
  id,
  path,
}: {
  id: string;
  path: string;
}) {
  const { t } = useTranslation();
  const { revalidate } = useRevalidator();
  const [open, show] = useState(false);
  const [project, setProject] = useState<ReturnType<typeof parseProject>>();
  const [failed, fail] = useState<ReturnType<typeof projectFailure>>();
  const [revision, reload] = useState(0);
  const [saving, save] = useState(false);
  const url = "/workspaces/" + id + "/project";
  useEffect(() => {
    if (!open) return;
    const controller = new AbortController();
    void httpRequest({ url, signal: controller.signal, parse: parseProject })
      .then((data) => {
        if (!controller.signal.aborted) setProject(data);
      })
      .catch((error: unknown) => {
        if (!controller.signal.aborted) fail(projectFailure(error));
      });
    return () => controller.abort();
  }, [open, url, revision]);
  async function submit() {
    if (!project || saving) return;
    save(true);
    fail(undefined);
    try {
      await httpRequest({
        url,
        method: "PUT",
        headers: { "X-ContextDepot-Management": "web" },
        data: {
          ...project,
          description: project.description.trim() || null,
          aliases: project.aliases
            .split("\n")
            .map((x) => x.trim())
            .filter(Boolean),
        },
        parse: parseProject,
      });
      toast.success(t("projectSaved"));
      show(false);
      setProject(undefined);
      void revalidate();
    } catch (error) {
      const reason = projectFailure(error);
      if (reason === "projectUnavailable") setProject(undefined);
      fail(reason);
    } finally {
      save(false);
    }
  }
  return (
    <Dialog
      open={open}
      onOpenChange={(v) => {
        if (!saving) {
          show(v);
          fail(undefined);
          setProject(undefined);
        }
      }}
    >
      <DialogTrigger asChild>
        <Button variant="outline" size="sm">
          {t("projectAssociation")}
        </Button>
      </DialogTrigger>
      <DialogContent className="max-h-[90dvh] overflow-y-auto">
        <DialogHeader>
          <DialogTitle>{t("projectAssociation")}</DialogTitle>
          <DialogDescription>{t("projectHint")}</DialogDescription>
        </DialogHeader>
        {failed && <p role="alert">{t(failed)}</p>}
        {(failed === "projectConflict" || (failed && !project)) && (
          <Button
            variant="outline"
            onClick={() => {
              setProject(undefined);
              fail(undefined);
              reload((value) => value + 1);
            }}
          >
            {t(project ? "projectDiscardReload" : "projectReload")}
          </Button>
        )}
        {!project && !failed && <p role="status">{t("projectLoading")}</p>}
        {project && (
          <>
            <label className="grid gap-2 text-sm">
              {t("projectAliases")}
              <Textarea
                disabled={saving}
                value={project.aliases}
                onChange={(e) =>
                  setProject({ ...project, aliases: e.target.value })
                }
              />
            </label>
            <label className="grid gap-2 text-sm">
              {t("projectKeywords")}
              <Textarea
                disabled={saving}
                maxLength={500}
                value={project.description}
                onChange={(e) =>
                  setProject({ ...project, description: e.target.value })
                }
              />
            </label>
            <details className="text-sm">
              <summary>{t("projectPin")}</summary>
              <p className="my-2">{t("projectPinHelp")}</p>
              <pre className="overflow-auto rounded-md bg-muted p-3 text-xs">
                {JSON.stringify(
                  {
                    workspaceMode: "explicit",
                    workspace: path,
                    expectedWorkspaceId: id,
                  },
                  null,
                  2,
                )}
              </pre>
            </details>
            <Button
              disabled={saving || failed === "projectConflict"}
              onClick={() => void submit()}
            >
              {t("projectSave")}
            </Button>
          </>
        )}
      </DialogContent>
    </Dialog>
  );
}
