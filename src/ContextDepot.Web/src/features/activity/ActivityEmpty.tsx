import type { ReactNode } from "react";
import type { LucideIcon } from "lucide-react";
import { Card } from "@/components/ui/card";
import {
  Empty,
  EmptyContent,
  EmptyDescription,
  EmptyHeader,
  EmptyMedia,
  EmptyTitle,
} from "@/components/ui/empty";

/** Keep empty ledgers on the same surface as populated records. */
export function ActivityEmpty({
  icon: Icon,
  title,
  description,
  children,
}: {
  icon: LucideIcon;
  title: string;
  description?: string;
  children?: ReactNode;
}) {
  return (
    <Card className="activity-record-surface gap-0 p-0">
      <Empty className="gap-4 border-0 px-4 py-10 md:p-10">
        <EmptyHeader>
          <EmptyMedia
            variant="icon"
            className="rounded-full border bg-muted text-muted-foreground"
          >
            <Icon aria-hidden="true" />
          </EmptyMedia>
          <EmptyTitle className="text-sm font-semibold tracking-normal">
            {title}
          </EmptyTitle>
          {description && <EmptyDescription>{description}</EmptyDescription>}
        </EmptyHeader>
        {children && <EmptyContent>{children}</EmptyContent>}
      </Empty>
    </Card>
  );
}
