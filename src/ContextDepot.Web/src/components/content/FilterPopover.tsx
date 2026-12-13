import { cn } from "@/lib/utils";
import type { ReactNode } from "react";
import { ChevronDownIcon, SlidersHorizontalIcon } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { FieldGroup } from "@/components/ui/field";
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from "@/components/ui/popover";
import "@/styles/filter-popover.css";

/** Shared filter control. Each page owns its draft, validation and reset behavior. */
export function FilterPopover({
  label,
  count,
  open,
  onOpenChange,
  onApply,
  triggerClassName,
  children,
  actions,
}: {
  label: string;
  count: number;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  onApply: () => void;
  triggerClassName?: string;
  children: ReactNode;
  actions: ReactNode;
}) {
  return (
    <Popover open={open} onOpenChange={onOpenChange}>
      <PopoverTrigger asChild>
        <Button
          variant="outline"
          type="button"
          className={cn("filter-popover-trigger", triggerClassName)}
        >
          <SlidersHorizontalIcon data-icon="inline-start" aria-hidden="true" />
          <span className="min-w-0 truncate">{label}</span>
          {count > 0 && <Badge variant="secondary">{count}</Badge>}
          <ChevronDownIcon
            className="filter-popover-chevron"
            data-icon="inline-end"
            aria-hidden="true"
          />
        </Button>
      </PopoverTrigger>
      <PopoverContent
        className="filter-popover"
        sideOffset={8}
        align="end"
        collisionPadding={12}
        aria-label={label}
      >
        <form
          noValidate
          onSubmit={(event) => {
            event.preventDefault();
            event.stopPropagation();
            onApply();
          }}
        >
          <FieldGroup className="filter-popover-fields">
            {children}
            <footer className="filter-popover-actions">{actions}</footer>
          </FieldGroup>
        </form>
      </PopoverContent>
    </Popover>
  );
}
