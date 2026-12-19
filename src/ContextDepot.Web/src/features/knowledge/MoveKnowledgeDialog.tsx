import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { FolderInputIcon } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from "@/components/ui/dialog";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { RadioGroup, RadioGroupItem } from "@/components/ui/radio-group";
import { PaginationBar } from "@/components/content/PaginationBar";
import { SubmitButton } from "@/components/content/SubmitButton";
import { useSpacePicker } from "@/features/spaces/use-space-picker";
import { useRequestScope } from "@/lib/request-scope";
import { moveKnowledge, moveRecovery } from "./knowledge-management-api";
import type { KnowledgePreview } from "./knowledge-models";

/** Require an explicit destination, showing its full path and the consequences before moving. */
export function MoveKnowledgeDialog({
  item,
  onMoved,
  onRefresh,
  disabled,
  iconOnly,
}: {
  item: KnowledgePreview;
  onMoved: () => void;
  onRefresh: () => void;
  disabled: boolean;
  iconOnly: boolean;
}) {
  const { t } = useTranslation();
  const [blocked, setBlocked] = useState<"refresh" | "denied">();
  const [confirmed, setConfirmed] = useState(false);
  const needsConsent = item.type === "context" && !confirmed;
  const [open, setOpen] = useState(false);
  const [selected, setSelected] = useState("");
  const [pending, setPending] = useState(false);
  const [error, setError] = useState("");
  const picker = useSpacePicker(open);
  const data = picker.data;
  const available =
    data?.items.filter((space) => space.path !== item.workspace) ?? [];
  const target = available.find((space) => space.id === selected);
  function reset() {
    setConfirmed(false);
    setSelected("");
    if (!blocked) setError("");
  }
  const request = useRequestScope({
    onGone: (code) => {
      reset();
      const action = moveRecovery(code);
      if (action === "close") {
        setOpen(false);
        toast.info(t("moveSourceGone"));
        onMoved();
      } else if (action === "reloadTargets") {
        toast.info(t("moveTargetGone"));
        picker.refresh();
      } else setBlocked("refresh");
    },
  });
  async function move() {
    if (
      blocked ||
      needsConsent ||
      !target ||
      pending ||
      picker.pending ||
      picker.error
    )
      return;
    if (!blocked) setError("");
    setPending(true);
    const result = await request.run((signal) =>
      moveKnowledge(item, target.id, confirmed, signal),
    );
    if (result.status === "cancelled") return;
    setPending(false);
    if (result.status === "done") {
      setOpen(false);
      toast.success(t("moveDone", { path: target.path }));
      onMoved();
    } else if (result.status === "conflict") {
      const action = moveRecovery(result.code);
      if (action === "moveDocumentConflict" || action === "moveContextConflict")
        setError(t(action));
      else {
        setError(
          t(
            action === "moveOutOfSync" || action === "moveIsolated"
              ? action
              : "moveFailed",
          ),
        );
        setBlocked("refresh");
      }
    } else if (result.status === "failed") {
      if (result.reason === "forbidden") setBlocked("denied");
      else if (result.reason === "unknown") setBlocked("refresh");
      else {
        setError(t("moveUnavailable"));
        setBlocked("refresh");
      }
    }
  }
  return (
    <Dialog
      open={open}
      onOpenChange={(value) => {
        if (pending) return;
        reset();
        picker.changeQuery("");
        setOpen(value);
      }}
    >
      <DialogTrigger asChild>
        <Button
          variant={iconOnly ? "ghost" : "outline"}
          size={iconOnly ? "icon" : "sm"}
          disabled={disabled}
          aria-label={t("moveTitle")}
          title={t("moveTitle")}
        >
          <FolderInputIcon aria-hidden="true" data-icon="inline-start" />
          {!iconOnly && t("moveAction")}
        </Button>
      </DialogTrigger>
      <DialogContent
        className="grid gap-4"
        closeDisabled={pending}
        closeLabel={t("cancel")}
      >
        <DialogHeader className="pr-9">
          <DialogTitle className="text-lg font-semibold">
            {t("moveTitle")}
          </DialogTitle>
          <DialogDescription className="text-sm break-words">
            {t("moveFrom", { title: item.title, path: item.workspace })}
          </DialogDescription>
        </DialogHeader>
        <Input
          type="search"
          disabled={pending}
          aria-label={t("moveSearch")}
          placeholder={t("moveSearch")}
          value={picker.query}
          onChange={(e) => {
            reset();
            picker.changeQuery(e.target.value);
          }}
        />
        {picker.error ? (
          <RequestFeedback
            compact
            title={t("moveListFailed")}
            failure={picker.error}
            onRetry={picker.error.retryable ? picker.refresh : undefined}
          />
        ) : picker.pending ? (
          <p role="status">{t("loading")}</p>
        ) : available.length ? (
          <RadioGroup
            className="max-h-[30dvh] overflow-y-auto gap-1"
            aria-label={t("moveTitle")}
            value={selected}
            disabled={pending}
            onValueChange={(id) => {
              setConfirmed(false);
              setSelected(id);
              if (!blocked) setError("");
            }}
          >
            {available.map((space) => (
              <Label
                key={space.id}
                className="cursor-pointer rounded-md border p-3 hover:bg-accent has-[[data-state=checked]]:border-primary has-[[data-state=checked]]:bg-accent"
              >
                <RadioGroupItem value={space.id} />
                <span className="grid min-w-0 gap-1">
                  <span className="truncate">{space.name}</span>
                  <span className="text-xs text-muted-foreground break-all">
                    {space.path}
                  </span>
                </span>
              </Label>
            ))}
          </RadioGroup>
        ) : (
          <p role="status" className="text-sm">
            {t("moveEmpty")}
          </p>
        )}
        {data && data.totalCount > data.pageSize && (
          <PaginationBar
            compact
            page={picker.page}
            pageSize={data.pageSize}
            totalCount={data.totalCount}
            ariaLabel={t("spacesPagination")}
            disabled={picker.pending || pending}
            onPageChange={(page) => {
              reset();
              picker.changePage(page);
            }}
          />
        )}
        {item.type === "context" ? (
          <Label className="items-start leading-relaxed">
            <Checkbox
              className="mt-1"
              checked={confirmed}
              disabled={!target || pending}
              onCheckedChange={(value) => setConfirmed(value === true)}
            />
            {t("moveContextHint")}
          </Label>
        ) : (
          <p className="text-sm text-muted-foreground">
            {t("moveDocumentHint")}
          </p>
        )}
        {target && (
          <p className="text-sm font-medium break-all" aria-live="polite">
            {t("moveTo", { path: target.path })}
          </p>
        )}
        {blocked && (
          <p role="alert" className="text-sm text-destructive">
            {blocked === "denied" ? t("moveDenied") : error || t("moveFailed")}
          </p>
        )}
        {!blocked && error && (
          <p role="alert" className="text-sm text-destructive">
            {error}
          </p>
        )}
        <DialogFooter>
          <Button
            variant="outline"
            disabled={pending}
            onClick={() => setOpen(false)}
          >
            {t("cancel")}
          </Button>
          {blocked === "refresh" ? (
            <Button
              onClick={() => {
                setOpen(false);
                setBlocked(undefined);
                onRefresh();
              }}
            >
              {t("moveRefresh")}
            </Button>
          ) : (
            <SubmitButton
              type="button"
              icon={FolderInputIcon}
              pending={pending}
              disabled={
                !!blocked ||
                needsConsent ||
                !target ||
                picker.pending ||
                !!picker.error
              }
              label={t("moveConfirm")}
              pendingLabel={t("movePending")}
              onClick={move}
            />
          )}
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
