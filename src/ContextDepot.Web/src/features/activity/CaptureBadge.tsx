import type { ReactNode } from "react";
import {
  CircleCheck,
  CircleDashed,
  CopyCheck,
  Clock3,
  CircleAlert,
  CircleHelp,
  ShieldCheck,
  FolderSearch,
  CircleMinus,
} from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { useCaptureText } from "./use-capture-text";

function presentation(status: string) {
  switch (status) {
    case "created":
      return { Icon: CircleCheck, tone: "saved" };
    case "reuseOnly":
    case "reuseWithExclusions":
    case "reused":
      return { Icon: CopyCheck, tone: "reuse" };
    case "failed":
    case "incomplete":
      return { Icon: CircleAlert, tone: "error" };
    case "awaitingWorkspace":
    case "ambiguous":
    case "noMatch":
      return { Icon: FolderSearch, tone: "attention" };
    case "waitingAssistant":
    case "waitingUser":
    case "queued":
    case "processing":
    case "retry":
    case "handoff":
    case "routing":
      return { Icon: Clock3, tone: "attention" };
    case "unknown":
      return { Icon: CircleHelp, tone: "neutral" };
    case "protected":
      return { Icon: ShieldCheck, tone: "neutral" };
    case "empty":
      return { Icon: CircleDashed, tone: "neutral" };
    default:
      return { Icon: CircleMinus, tone: "neutral" };
  }
}

/** Use the same non-color cues for saved, reused, unresolved and skipped turns in all views. */
export function CaptureBadge({
  status,
  children,
}: {
  status: string;
  children?: ReactNode;
}) {
  const { label } = useCaptureText();
  const { Icon, tone } = presentation(status);
  return (
    <Badge variant="secondary" className="capture-badge" data-tone={tone}>
      <Icon aria-hidden="true" />
      {children ?? label(status)}
    </Badge>
  );
}
