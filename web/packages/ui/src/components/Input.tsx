import type { InputHTMLAttributes, Ref } from "react";
import { cn } from "../cn";

/** Shared look of text controls (input, select): token colours, 40px height, invalid state. */
export const controlClassName =
  "block w-full min-w-0 rounded-control border border-border-input bg-surface text-fg text-sm " +
  "h-(--alias-control-height-md) px-3 placeholder:text-fg-subtle " +
  "disabled:cursor-not-allowed disabled:bg-surface-sunken disabled:text-fg-muted " +
  "aria-invalid:border-danger-fg aria-invalid:border-2";

export interface InputProps extends InputHTMLAttributes<HTMLInputElement> {
  readonly ref?: Ref<HTMLInputElement>;
}

/** Text input. Use inside `Field` for the label, hint and error message. */
export function Input({ className, type, ref, ...props }: InputProps) {
  return (
    <input ref={ref} type={type ?? "text"} className={cn(controlClassName, className)} {...props} />
  );
}
