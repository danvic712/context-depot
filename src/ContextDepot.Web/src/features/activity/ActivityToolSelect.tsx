import { useState } from "react";
import { CheckIcon, ChevronsUpDownIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import {
  Command,
  CommandEmpty,
  CommandGroup,
  CommandInput,
  CommandItem,
  CommandList,
  CommandSeparator,
} from "@/components/ui/command";
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from "@/components/ui/popover";
import { activityToolCopy } from "./activity-tool-copy";

const allTools = ":all:";

/** Filters and selects a tool locally without submitting the activity query. */
export function ActivityToolSelect({
  tools,
  value,
  onChange,
}: {
  tools: string[];
  value?: string;
  onChange(value?: string): void;
}) {
  const { t } = useTranslation("activity");
  const [open, setOpen] = useState(false);
  const allLabel = t("calls.allTools");
  const toolLabel = t("calls.tool");
  const visibleTools = new Set(tools);
  if (value) visibleTools.add(value);
  const currentTitle = value
    ? (activityToolCopy(t, value).title ?? value)
    : allLabel;

  function pick(tool?: string) {
    onChange(tool);
    setOpen(false);
  }

  function selectedMark(selected: boolean) {
    return (
      <span className="ms-auto flex size-4 shrink-0 items-center justify-center">
        {selected && (
          <>
            <CheckIcon className="size-4" aria-hidden="true" />
            <span className="sr-only">{t("calls.selectedTool")}</span>
          </>
        )}
      </span>
    );
  }

  return (
    <Popover open={open} onOpenChange={setOpen}>
      <PopoverTrigger asChild>
        <Button
          type="button"
          variant="outline"
          aria-label={`${toolLabel}: ${currentTitle}`}
          className="activity-filter-control justify-between font-normal sm:max-w-40"
        >
          <span className="min-w-0 truncate">{currentTitle}</span>
          <ChevronsUpDownIcon className="opacity-50" aria-hidden="true" />
        </Button>
      </PopoverTrigger>
      <PopoverContent
        align="start"
        collisionPadding={8}
        aria-label={toolLabel}
        className="activity-tool-options p-0"
      >
        <Command label={toolLabel} defaultValue={value ?? allTools}>
          <CommandInput placeholder={t("calls.findTool")} />
          <CommandList>
            <CommandEmpty>{t("calls.noToolsMatch")}</CommandEmpty>
            <CommandGroup>
              <CommandItem
                value={allTools}
                keywords={[allLabel]}
                onSelect={() => pick()}
                className="min-h-11"
              >
                {allLabel}
                {selectedMark(!value)}
              </CommandItem>
            </CommandGroup>
            {visibleTools.size > 0 && <CommandSeparator />}
            <CommandGroup>
              {[...visibleTools].map((tool) => {
                const { title, description } = activityToolCopy(t, tool);
                return (
                  <CommandItem
                    key={tool}
                    value={tool}
                    keywords={title ? [title] : undefined}
                    onSelect={() => pick(tool)}
                    className="min-h-11"
                  >
                    <span className="grid min-w-0 flex-1 gap-0.5">
                      <span className="flex flex-wrap items-baseline gap-x-3 gap-y-0.5 [overflow-wrap:anywhere]">
                        {title && (
                          <strong className="font-semibold">{title}</strong>
                        )}
                        {title !== tool && (
                          <code className="ms-auto max-w-full min-w-0 text-end text-xs text-muted-foreground">
                            {tool}
                          </code>
                        )}
                      </span>
                      {description && (
                        <span className="text-xs text-muted-foreground">
                          {description}
                        </span>
                      )}
                    </span>
                    {selectedMark(value === tool)}
                  </CommandItem>
                );
              })}
            </CommandGroup>
          </CommandList>
        </Command>
      </PopoverContent>
    </Popover>
  );
}
