import type { ButtonHTMLAttributes, ReactNode, Ref } from "react";
import { cn } from "../cn";
import { buttonClassName, type ButtonSize, type ButtonVariant } from "./button-styles";

const squareSize: Record<ButtonSize, string> = {
  sm: "w-(--alias-control-height-sm) px-0",
  md: "w-(--alias-control-height-md) px-0",
  lg: "w-(--alias-control-height-lg) px-0",
};

export interface IconButtonProps extends Omit<ButtonHTMLAttributes<HTMLButtonElement>, "children"> {
  /** Accessible name (translated); also shown as a tooltip. Required: the button has no visible text. */
  readonly label: string;
  readonly icon: ReactNode;
  readonly variant?: ButtonVariant;
  readonly size?: ButtonSize;
  readonly ref?: Ref<HTMLButtonElement>;
}

/** Square icon-only button with a mandatory accessible name. */
export function IconButton({
  label,
  icon,
  variant = "ghost",
  size = "md",
  className,
  type,
  ref,
  ...props
}: IconButtonProps) {
  return (
    <button
      ref={ref}
      type={type ?? "button"}
      aria-label={label}
      title={label}
      className={buttonClassName(variant, size, cn(squareSize[size], className))}
      {...props}
    >
      <span aria-hidden="true" className="contents">
        {icon}
      </span>
    </button>
  );
}
