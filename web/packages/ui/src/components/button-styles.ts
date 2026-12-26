// Button variants and sizes, shared by Button, IconButton and links styled as buttons.
import { cn } from "../cn";

export type ButtonVariant = "primary" | "secondary" | "ghost" | "danger";
export type ButtonSize = "sm" | "md" | "lg";

// A button is as wide as its text on one line. Only when that is wider than its container (large text on a phone,
// WCAG 1.4.4) does the text wrap, and the button gets taller; it never leaves the screen (T09b).
const base =
  "inline-flex max-w-full shrink-0 items-center justify-center gap-2 rounded-control font-semibold " +
  "transition-colors duration-(--alias-motion-fast) select-none " +
  "disabled:cursor-not-allowed disabled:opacity-60 aria-disabled:cursor-not-allowed aria-disabled:opacity-60 " +
  "[&_svg]:size-4 [&_svg]:shrink-0";

// Médina: primary = ink navy (sky with navy text inside the ink band, tokens.css); secondary = warm white
// with the stone control border and navy text. Disabled and aria-disabled (loading, pagination ends) buttons
// keep their resting background on hover and press, so an inactive button never looks interactive (N7).
const variantClasses: Record<ButtonVariant, string> = {
  primary:
    "bg-action text-on-action hover:bg-action-hover active:bg-action-active " +
    "disabled:hover:bg-action disabled:active:bg-action aria-disabled:hover:bg-action aria-disabled:active:bg-action",
  secondary:
    "border border-border-input bg-surface text-fg-strong hover:bg-surface-hover active:bg-surface-sunken " +
    "disabled:hover:bg-surface disabled:active:bg-surface aria-disabled:hover:bg-surface aria-disabled:active:bg-surface",
  ghost:
    "bg-transparent text-fg hover:bg-surface-sunken active:bg-surface-sunken " +
    "disabled:hover:bg-transparent disabled:active:bg-transparent aria-disabled:hover:bg-transparent aria-disabled:active:bg-transparent",
  danger:
    "bg-action-danger text-on-action hover:bg-action-danger-hover " +
    "disabled:hover:bg-action-danger disabled:active:bg-action-danger aria-disabled:hover:bg-action-danger aria-disabled:active:bg-action-danger",
};

const sizeClasses: Record<ButtonSize, string> = {
  sm: "min-h-(--alias-control-height-sm) px-3 text-sm",
  md: "min-h-(--alias-control-height-md) py-1 px-(--alias-control-padding-x) text-sm",
  lg: "min-h-(--alias-control-height-lg) py-1 px-5 text-base",
};

/** Class names of a button, for links styled as buttons (`<a className={buttonClassName()}>`). */
export function buttonClassName(
  variant: ButtonVariant = "primary",
  size: ButtonSize = "md",
  className?: string,
): string {
  return cn(base, variantClasses[variant], sizeClasses[size], className);
}
