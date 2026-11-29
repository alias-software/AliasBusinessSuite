import { CircleAlert, CircleCheck, Info, TriangleAlert, type LucideIcon } from "lucide-react";
import type { StatusTone } from "./toast-context";

/** Icon per tone: status is never conveyed by colour alone (WCAG 1.4.1). */
export const toneIcons: Record<StatusTone, LucideIcon> = {
  success: CircleCheck,
  info: Info,
  warning: TriangleAlert,
  danger: CircleAlert,
};

export const toneClasses: Record<StatusTone, string> = {
  success: "border-success-border bg-success-bg text-success-fg",
  info: "border-info-border bg-info-bg text-info-fg",
  warning: "border-warning-border bg-warning-bg text-warning-fg",
  danger: "border-danger-border bg-danger-bg text-danger-fg",
};
