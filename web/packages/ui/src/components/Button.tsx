import { Slot } from "@radix-ui/react-slot";
import { LoaderCircle } from "lucide-react";
import type { ButtonHTMLAttributes, ReactNode, Ref } from "react";
import { buttonClassName, type ButtonSize, type ButtonVariant } from "./button-styles";

export interface ButtonProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  readonly variant?: ButtonVariant;
  readonly size?: ButtonSize;
  /** Shows a spinner, marks the button busy and prevents a second submission. */
  readonly loading?: boolean;
  /** Icon before the label (mirrors automatically only if you add `rtl:-scale-x-100`). */
  readonly icon?: ReactNode;
  /** Render the child element (e.g. a router link) with the button styles. */
  readonly asChild?: boolean;
  readonly ref?: Ref<HTMLButtonElement>;
}

/** Button with primary/secondary/ghost/danger variants; type="button" unless set otherwise. */
export function Button({
  variant = "primary",
  size = "md",
  loading = false,
  icon,
  asChild = false,
  className,
  children,
  disabled,
  type,
  ref,
  ...props
}: ButtonProps) {
  const classes = buttonClassName(variant, size, className);
  if (asChild) {
    return (
      <Slot className={classes} ref={ref} {...props}>
        {children}
      </Slot>
    );
  }
  return (
    <button
      ref={ref}
      type={type ?? "button"}
      className={classes}
      disabled={disabled === true || loading}
      aria-busy={loading || undefined}
      {...props}
    >
      {loading ? <LoaderCircle aria-hidden="true" className="animate-spin" /> : icon}
      {children}
    </button>
  );
}
