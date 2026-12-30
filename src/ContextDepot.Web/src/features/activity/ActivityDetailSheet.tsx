import { X } from "lucide-react";
import { useCallback, useLayoutEffect, useRef, type ReactNode } from "react";
import { useLocation } from "react-router";
import { useTranslation } from "react-i18next";
import { createSheetMotion } from "@/lib/sheet-motion";
import { Button } from "@/components/ui/button";
import {
  Sheet,
  SheetClose,
  SheetContent,
  SheetHeader,
  SheetFooter,
  SheetTitle,
} from "@/components/ui/sheet";

/** Shared drawer for a call or turn. Call navigation restores its own history anchor. */
export function ActivityDetailSheet({
  heading,
  children,
  onClose,
  routeRestoresFocus = false,
}: {
  heading: string;
  children: ReactNode;
  onClose(): void;
  routeRestoresFocus?: boolean;
}) {
  const { t } = useTranslation("activity");
  const title = useRef<HTMLHeadingElement>(null);
  const trigger = useRef<HTMLElement | null>(null);
  const overlay = useRef<HTMLDivElement>(null);
  const motion = useRef<ReturnType<typeof createSheetMotion> | null>(null);
  const closing = useRef(false);
  const { key } = useLocation();
  const finish = useRef(onClose);
  useLayoutEffect(() => {
    finish.current = onClose;
  }, [onClose]);

  // A history change can keep this drawer mounted (e.g. Back from a round).
  // In that case the new destination supersedes an in-flight dismissal.
  useLayoutEffect(() => {
    if (closing.current) {
      closing.current = false;
      motion.current?.open();
    }
  }, [key]);

  const attach = useCallback((node: HTMLDivElement | null) => {
    motion.current?.dispose();
    motion.current = node
      ? createSheetMotion(node, overlay.current, () => finish.current(), 0.21)
      : null;
  }, []);

  return (
    <Sheet
      open
      onOpenChange={(open) => {
        if (open || closing.current) return;
        closing.current = true;
        if (motion.current) motion.current.close();
        else onClose();
      }}
    >
      <SheetContent
        ref={attach}
        overlayProps={{ ref: overlay, className: "activity-sheet-overlay" }}
        onClickCapture={(event) => {
          if (closing.current) {
            event.preventDefault();
            event.stopPropagation();
          }
        }}
        showCloseButton={false}
        aria-describedby={undefined}
        className="activity-sheet w-full gap-0 border-l-0 bg-popover text-popover-foreground sm:max-w-none md:w-[32rem] md:border-l"
        onOpenAutoFocus={(event) => {
          event.preventDefault();
          trigger.current =
            document.activeElement instanceof HTMLElement
              ? document.activeElement
              : null;
          title.current?.focus();
        }}
        onCloseAutoFocus={(event) => {
          event.preventDefault();
          if (!routeRestoresFocus)
            trigger.current?.focus({ preventScroll: true });
        }}
      >
        <SheetHeader className="shrink-0 flex-row items-center justify-between gap-3 border-b py-2 ps-5 pe-2">
          <SheetTitle
            ref={title}
            tabIndex={-1}
            className="rounded-[var(--radius-control)] text-lg focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
          >
            {heading}
          </SheetTitle>
          <SheetClose asChild>
            <Button
              type="button"
              variant="ghost"
              size="icon"
              className="min-h-11 min-w-11 text-muted-foreground hover:text-foreground"
              aria-label={t("detail.close")}
              title={t("detail.close")}
            >
              <X aria-hidden="true" className="size-5" />
            </Button>
          </SheetClose>
        </SheetHeader>
        {children}
      </SheetContent>
    </Sheet>
  );
}

/** Only the body scrolls. Actions keep their own space below the scroll viewport. */
export function ActivityDetailBody({
  label,
  actions,
  children,
}: {
  label: string;
  actions?: ReactNode;
  children: ReactNode;
}) {
  return (
    <>
      <section
        aria-label={label}
        tabIndex={0}
        className="activity-sheet-body min-h-0 flex-1 overflow-y-auto overscroll-contain"
      >
        {children}
      </section>
      {actions && (
        <SheetFooter className="activity-sheet-actions flex-none flex-row flex-wrap items-center justify-end border-t">
          {actions}
        </SheetFooter>
      )}
    </>
  );
}
