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
import { type KnowledgePreview } from "@/features/knowledge/knowledge-models";
import { deleteKnowledge } from "./knowledge-management-api";

export function DeleteKnowledgeDialog({
  item,
  onDeleted,
  onRefresh,
  disabled = false,
  iconOnly = true,
}: {
  item: Pick<KnowledgePreview, "id" | "type" | "title" | "updatedAt"> & {
    path?: string;
  };
  onDeleted: () => void;
  onRefresh: () => void;
  disabled?: boolean;
  iconOnly?: boolean;
}) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const [pending, setPending] = useState(false);
  const [error, setError] = useState<string>();
  const [changed, setChanged] = useState(false);
  const request = useRequestScope({
    goneMessage: t("spacesDocumentAlreadyDeleted"),
    onGone: () => {
      setOpen(false);
      onDeleted();
    },
  });
  async function remove() {
    if (pending || changed) return;
    setPending(true);
    setError(undefined);
    const outcome = await request.run((signal) =>
      deleteKnowledge(item, signal),
    );
    if (outcome.status === "cancelled") return;
    setPending(false);
    if (outcome.status === "done") {
      setOpen(false);
      toast.success(t("spacesDocumentDeleted"));
      onDeleted();
    } else if (outcome.status === "conflict") {
      setChanged(true);
      setError(t("spacesDeleteChanged"));
    } else if (outcome.status === "failed") {
      setError(t("spacesDeleteFailedWhy"));
    }
  }
  return (
    <AlertDialog
      open={open}
      onOpenChange={(value) => {
        if (pending) return;
        setOpen(value);
        if (value) {
          setError(undefined);
          setChanged(false);
        }
      }}
    >
      <AlertDialogTrigger asChild>
        <Button
          variant={iconOnly ? "ghost" : "outline"}
          size={iconOnly ? "icon" : "sm"}
          className={iconOnly ? "archived-document-delete" : undefined}
          disabled={disabled}
          aria-label={t("spacesDeleteDocument", { title: item.title })}
          title={t("spacesDeleteDocument", { title: item.title })}
        >
          <Trash2Icon data-icon="inline-start" aria-hidden="true" />
          {!iconOnly && t("spacesDeleteAction")}
        </Button>
      </AlertDialogTrigger>
      <AlertDialogContent
        className="archived-document-confirm"
        onEscapeKeyDown={(event) => {
          if (pending) event.preventDefault();
        }}
      >
        <AlertDialogHeader>
          <AlertDialogTitle>{t("spacesDeleteTitle")}</AlertDialogTitle>
          <AlertDialogDescription>
            {t("spacesDeleteDescription", { title: item.title })}
          </AlertDialogDescription>
        </AlertDialogHeader>
        {item.path && (
          <code className="archived-document-confirm-path">{item.path}</code>
        )}
        {error && (
          <RequestFeedback
            compact
            title={t("spacesDeleteFailed")}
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
            disabled={changed}
            pending={pending}
            icon={Trash2Icon}
            label={t("spacesDeletePermanently")}
            pendingLabel={t("spacesDeletingDocument")}
            onClick={() => void remove()}
          />
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}
