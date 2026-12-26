import {
  Check,
  CircleAlert,
  CircleDashed,
  Info,
  Target,
  TriangleAlert,
  type LucideIcon,
} from "lucide-react";
import type { ReactNode } from "react";
import { cn } from "../cn";

export type BadgeTone = "success" | "info" | "warning" | "danger" | "discovery" | "neutral";

export interface BadgeProps {
  readonly tone?: BadgeTone;
  /** Icon before the text (default per tone); the text always states the status too. */
  readonly icon?: LucideIcon;
  /** Status text (translated). */
  readonly children: ReactNode;
  readonly className?: string;
}

const defaultIcons: Record<BadgeTone, LucideIcon> = {
  success: Check,
  info: Info,
  warning: TriangleAlert,
  danger: CircleAlert,
  discovery: Target,
  neutral: CircleDashed,
};

const toneClasses: Record<BadgeTone, string> = {
  success: "bg-success-bg text-success-fg",
  info: "bg-info-bg text-info-fg",
  warning: "bg-warning-bg text-warning-fg",
  danger: "bg-danger-bg text-danger-fg",
  discovery: "bg-discovery-bg text-discovery-fg",
  neutral: "bg-neutral-bg text-neutral-fg",
};

/**
 * Status chip (Médina): pill with an icon and the status text — never colour alone (WCAG 1.4.1). Every
 * text/background pair is >= 4.5:1 (tokens.test.ts).
 */
export function Badge({ tone = "neutral", icon, children, className }: BadgeProps) {
  const Icon = icon ?? defaultIcons[tone];
  return (
    <span
      className={cn(
        "inline-flex h-6.5 max-w-full items-center gap-1.5 rounded-full ps-2.5 pe-3 text-xs font-semibold whitespace-nowrap max-2xs:h-auto max-2xs:py-0.5 max-2xs:whitespace-normal",
        toneClasses[tone],
        className,
      )}
    >
      <Icon aria-hidden="true" className="size-3.5 shrink-0" strokeWidth={2.5} />
      <span className="truncate max-2xs:wrap-anywhere max-2xs:whitespace-normal">{children}</span>
    </span>
  );
}
