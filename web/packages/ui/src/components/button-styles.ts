// Button variants and sizes, shared by Button, IconButton and links styled as buttons.
import { cn } from "../cn";

export type ButtonVariant = "primary" | "secondary" | "ghost" | "danger";
export type ButtonSize = "sm" | "md" | "lg";

const base =
  "inline-flex shrink-0 items-center justify-center gap-2 rounded-control font-medium whitespace-nowrap " +
  "transition-colors duration-(--alias-motion-fast) select-none " +
  "disabled:cursor-not-allowed disabled:opacity-60 aria-disabled:cursor-not-allowed aria-disabled:opacity-60 " +
  "[&_svg]:size-4 [&_svg]:shrink-0";

const variantClasses: Record<ButtonVariant, string> = {
  primary:
    "bg-action text-on-action hover:bg-action-hover active:bg-action-active disabled:hover:bg-action",
  secondary:
    "border border-border-input bg-surface text-fg hover:bg-surface-hover active:bg-surface-sunken",
  ghost: "bg-transparent text-fg hover:bg-surface-sunken active:bg-surface-sunken",
  danger: "bg-action-danger text-on-action hover:bg-action-danger-hover",
};

const sizeClasses: Record<ButtonSize, string> = {
  sm: "h-(--alias-control-height-sm) px-3 text-sm",
  md: "h-(--alias-control-height-md) px-(--alias-control-padding-x) text-sm",
  lg: "h-(--alias-control-height-lg) px-5 text-base",
};

/** Class names of a button, for links styled as buttons (`<a className={buttonClassName()}>`). */
export function buttonClassName(
  variant: ButtonVariant = "primary",
  size: ButtonSize = "md",
  className?: string,
): string {
  return cn(base, variantClasses[variant], sizeClasses[size], className);
}
