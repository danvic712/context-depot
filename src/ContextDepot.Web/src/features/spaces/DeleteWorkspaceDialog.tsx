import "@/styles/knowledge-delete.css";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { Trash2Icon } from "lucide-react";
import { Button } from "@/components/ui/button";
import {
  AlertDialog,
  AlertDialogTrigger,
  AlertDialogContent,
  AlertDialogHeader,
  AlertDialogTitle,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogCancel,
} from "@/components/ui/alert-dialog";
import { SubmitButton } from "@/components/content/SubmitButton";
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import { useRequestScope } from "@/lib/request-scope";
import { getSpace } from "./spaces-api";
import type { WorkspaceSummary } from "./workspace-summary";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  deleteWorkspace,
  previewWorkspaceDeletion,
} from "./workspace-management-api";

/** Confirms deletion of the displayed workspace and its reviewed subtree. */
export function DeleteWorkspaceDialog({
  space,
  onDeleted,
  onRefresh,
}: {
  space: WorkspaceSummary;
  onDeleted: () => void;
  onRefresh: () => void;
}) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const [pending, setPending] = useState(false);
  const [error, setError] = useState<string>();
  const [preview, setPreview] =
    useState<Awaited<ReturnType<typeof previewWorkspaceDeletion>>>();
  const [confirmation, setConfirmation] = useState("");
  const confirmed =
    preview && confirmation === preview.path && preview.path === space.path;
  const request = useRequestScope({
    goneMessage: t("spacesWorkspaceGone"),
    onGone: () => {
      setOpen(false);
      onDeleted();
    },
  });
  async function loadPreview() {
    const outcome = await request.run((signal) =>
      previewWorkspaceDeletion(space.id, signal),
    );
    if (outcome.status === "cancelled" || outcome.status === "gone") return;
    if (outcome.status === "failed")
      setError(
        t(
          outcome.reason === "forbidden"
            ? "requestForbiddenWhy"
            : "requestUnavailableWhy",
        ),
      );
    else if (outcome.status === "conflict")
      setError(t("spacesDeleteScopeChanged"));
    else if (outcome.value.path !== space.path)
      setError(t("spacesDeleteScopeChanged"));
    else setPreview(outcome.value);
  }
  async function remove() {
    if (pending || !confirmed || !preview) return;
    setPending(true);
    setConfirmation("");
    setError(undefined);
    const outcome = await request.run((signal) =>
      deleteWorkspace(space.id, preview.revision, signal),
    );
    if (outcome.status === "cancelled") return;
    if (outcome.status === "done") {
      setOpen(false);
      toast.success(t("spacesWorkspaceDeleted"));
      onDeleted();
    } else if (outcome.status === "conflict") {
      setPreview(undefined);
      setError(t("spacesDeleteScopeChanged"));
    } else if (outcome.status === "failed") {
      setPreview(undefined);
      setConfirmation("");
      if (outcome.reason === "forbidden") setError(t("requestForbiddenWhy"));
      else {
        // A failed response can follow a successful commit. Only re-read the target, never retry DELETE.
        const check = await request.run((signal) => getSpace(space.id, signal));
        if (check.status === "cancelled") return;
        if (check.status !== "gone")
          setError(
            t(
              check.status !== "done"
                ? "spacesDeletionUnknown"
                : outcome.reason === "unknown"
                  ? "spacesDeletionPending"
                  : "spacesDeletionStillExists",
            ),
          );
      }
    }
    setPending(false);
  }
  return (
    <AlertDialog
      open={open}
      onOpenChange={(value) => {
        if (pending) return;
        request.cancel();
        setOpen(value);
        if (value) {
          setPending(false);
          setError(undefined);
          setPreview(undefined);
          setConfirmation("");
          void loadPreview();
        }
      }}
    >
      <AlertDialogTrigger asChild>
        <Button
          variant="outline"
          size="icon"
          className="space-delete-action"
          aria-label={t("spacesDeleteWorkspace")}
          title={t("spacesDeleteWorkspace")}
        >
          <Trash2Icon aria-hidden="true" />
        </Button>
      </AlertDialogTrigger>
      <AlertDialogContent
        className="archived-document-confirm"
        onEscapeKeyDown={(event) => {
          if (pending) event.preventDefault();
        }}
      >
        <AlertDialogHeader>
          <AlertDialogTitle>
            {t("spacesDeleteWorkspaceTitle", { name: space.name })}
          </AlertDialogTitle>
          <AlertDialogDescription>
            {t("spacesDeleteWorkspaceHint")}
          </AlertDialogDescription>
        </AlertDialogHeader>
        {preview ? (
          <>
            <p className="text-sm font-medium" role="status">
              {t("spacesDeleteScope", {
                descendants: preview.descendants,
                contexts: preview.contexts,
                documents: preview.documents,
              })}
            </p>
            <Label htmlFor="confirm-workspace-path">
              {t("spacesConfirmPath")}
            </Label>
            <code className="archived-document-confirm-path">
              {preview.path}
            </code>
            <Input
              id="confirm-workspace-path"
              autoComplete="off"
              spellCheck={false}
              disabled={pending}
              value={confirmation}
              onChange={(event) => setConfirmation(event.target.value)}
            />
          </>
        ) : (
          !error && <p role="status">{t("spacesDeleteCalculating")}</p>
        )}
        {error && (
          <RequestFeedback
            compact
            title={t("spacesWorkspaceDeleteFailed")}
            description={error}
            recoveryAction={{
              label: t("spacesRefreshArchive"),
              onClick: () => {
                setOpen(false);
                onRefresh();
              },
            }}
          />
        )}
        <AlertDialogFooter>
          <AlertDialogCancel disabled={pending}>
            {t("cancel")}
          </AlertDialogCancel>
          <SubmitButton
            type="button"
            variant="destructive"
            disabled={!confirmed}
            pending={pending}
            icon={Trash2Icon}
            label={t("spacesDeletePermanently")}
            pendingLabel={t("spacesDeletingWorkspace")}
            onClick={() => void remove()}
          />
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}
