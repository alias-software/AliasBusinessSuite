import type { LucideIcon } from "lucide-react";
import type { ReactNode } from "react";
import { cn } from "../cn";
import { archShapeClassName } from "./arch";

/** Heading level of the state's title; 1 only when the state is the whole page (e.g. a crash screen). */
export type HeadingLevel = 1 | 2 | 3 | 4;

export interface StateMessageProps {
  readonly icon: LucideIcon;
  readonly title: string;
  readonly description?: string | undefined;
  readonly headingLevel?: HeadingLevel | undefined;
  readonly tone?: "neutral" | "danger" | "warning";
  readonly role?: "alert" | "status";
  readonly action?: ReactNode;
  readonly children?: ReactNode;
  readonly className?: string | undefined;
}

const iconTone = {
  neutral: "bg-surface-sunken text-fg-strong",
  danger: "bg-danger-bg text-danger-fg",
  warning: "bg-warning-bg text-warning-fg",
} as const;

const headings = { 1: "h1", 2: "h2", 3: "h3", 4: "h4" } as const;

/**
 * Shared layout of the empty, error and permission-denied states: icon in a Médina arch, heading, text,
 * action.
 */
export function StateMessage({
  icon: Icon,
  title,
  description,
  headingLevel = 2,
  tone = "neutral",
  role,
  action,
  children,
  className,
}: StateMessageProps) {
  const Heading = headings[headingLevel];
  return (
    <div
      role={role}
      className={cn(
        "mx-auto flex max-w-md flex-col items-center gap-3 px-4 py-10 text-center",
        className,
      )}
    >
      <span
        className={cn(
          "flex items-center justify-center pt-1 [--alias-arch-w:var(--alias-state-icon-size)]",
          archShapeClassName,
          iconTone[tone],
        )}
      >
        <Icon aria-hidden="true" className="size-6" />
      </span>
      <Heading className="text-lg font-bold tracking-tight text-fg-strong">{title}</Heading>
      {description ? <p className="text-sm text-fg-muted">{description}</p> : null}
      {children}
      {action ? <div className="mt-2 flex flex-wrap justify-center gap-2">{action}</div> : null}
    </div>
  );
}
