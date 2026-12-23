import * as React from "react";
import { Switch as SwitchPrimitive } from "radix-ui";
import { cn } from "cn";

/** A pending save locks input without dimming otherwise available switches. */
function Switch({
  pending = false,
  disabled,
  className,
  ...props
}: React.ComponentProps<typeof SwitchPrimitive.Root> & { pending?: boolean }) {
  return (
    <SwitchPrimitive.Root
      data-slot="switch"
      disabled={disabled || pending}
      data-pending={pending && !disabled ? "" : undefined}
      className={cn(
        "inline-flex h-6 w-11 shrink-0 items-center rounded-full border border-transparent bg-input outline-none transition-colors focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50 data-[state=checked]:bg-primary",
        "disabled:cursor-not-allowed disabled:opacity-50 data-pending:disabled:cursor-wait data-pending:disabled:opacity-100",
        className,
      )}
      {...props}
    >
      <SwitchPrimitive.Thumb
        data-slot="switch-thumb"
        className="pointer-events-none block size-5 translate-x-0.5 rounded-full bg-background shadow-xs transition-transform data-[state=checked]:translate-x-5 motion-reduce:transition-none"
      />
    </SwitchPrimitive.Root>
  );
}

export { Switch };
