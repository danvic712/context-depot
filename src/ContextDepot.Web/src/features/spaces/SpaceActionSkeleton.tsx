import type { ComponentProps } from "react";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { cn } from "@/lib/utils";

/** Size an inert placeholder with the same label, icon and button styles. */
export function SpaceActionSkeleton({
  children,
  className,
  size,
  variant,
}: Pick<
  ComponentProps<typeof Button>,
  "children" | "className" | "size" | "variant"
>) {
  return (
    <Button
      asChild
      size={size}
      variant={variant}
      className={cn("space-action-skeleton", className)}
    >
      <span aria-hidden="true">
        {children}
        <Skeleton as="span" />
      </span>
    </Button>
  );
}
