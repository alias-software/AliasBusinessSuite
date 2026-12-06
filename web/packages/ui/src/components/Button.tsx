import { useTranslation } from "@alias/i18n";
import { Slot } from "@radix-ui/react-slot";
import { LoaderCircle } from "lucide-react";
import type { ButtonHTMLAttributes, MouseEvent, ReactNode, Ref } from "react";
import { buttonClassName, type ButtonSize, type ButtonVariant } from "./button-styles";

interface ButtonBaseProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  readonly variant?: ButtonVariant;
  readonly size?: ButtonSize;
  readonly ref?: Ref<HTMLButtonElement>;
}

interface NativeButtonProps extends ButtonBaseProps {
  /**
   * Shows a spinner and ignores activation (no second submission) while keeping the button focusable
   * (`aria-disabled`, not `disabled`, so keyboard focus is not lost). When the prop is set, a polite status
   * region next to the button announces the loading text.
   */
  readonly loading?: boolean;
  /** Announced while loading (translated); default "Loading…". */
  readonly loadingLabel?: string;
  /** Icon before the label (mirrors automatically only if you add `rtl:-scale-x-100`). */
  readonly icon?: ReactNode;
  readonly asChild?: false;
}

interface AsChildButtonProps extends ButtonBaseProps {
  /**
   * Render the single child element (e.g. a router link) with the button styles. The child supplies its
   * own content, so `icon`, `loading` and `loadingLabel` are not available (type error, review N-5): put
   * the icon inside the child, and use a real button for actions that load. With `aria-disabled` the
   * child stays focusable and its activation (click, Enter) is ignored, including the child's own
   * onClick and a link's navigation.
   */
  readonly asChild: true;
  readonly loading?: never;
  readonly loadingLabel?: never;
  readonly icon?: never;
}

export type ButtonProps = NativeButtonProps | AsChildButtonProps;

/**
 * Button with primary/secondary/ghost/danger variants; type="button" unless set otherwise. With
 * `aria-disabled` (or while loading) it stays focusable but ignores clicks and form submission.
 */
export function Button({
  variant = "primary",
  size = "md",
  loading,
  loadingLabel,
  icon,
  asChild = false,
  className,
  children,
  disabled,
  type,
  onClick,
  ref,
  ...props
}: ButtonProps) {
  const { t } = useTranslation("ui");
  const classes = buttonClassName(variant, size, className);
  const busy = loading === true;
  const ariaDisabled = props["aria-disabled"];
  const inactive = busy || ariaDisabled === true || ariaDisabled === "true";
  if (asChild) {
    const { onClickCapture, ...slotProps } = props;
    return (
      <Slot
        className={classes}
        ref={ref}
        onClick={onClick}
        {...slotProps}
        onClickCapture={(event: MouseEvent<HTMLButtonElement>) => {
          onClickCapture?.(event);
          if (!inactive) return;
          // Review R2-2: the capture phase runs before the child's own onClick (Slot calls the child's
          // handlers first in the bubble phase); stopping here also stops them, and preventDefault stops
          // the link navigation, also for Enter on a focused link.
          event.preventDefault();
          event.stopPropagation();
        }}
      >
        {children}
      </Slot>
    );
  }
  return (
    <>
      <button
        ref={ref}
        type={type ?? "button"}
        className={classes}
        disabled={disabled}
        {...props}
        aria-disabled={inactive || undefined}
        aria-busy={busy || undefined}
        onClick={(event) => {
          if (inactive) {
            // Also stops the implicit submission of a form.
            event.preventDefault();
            return;
          }
          onClick?.(event);
        }}
      >
        {busy ? <LoaderCircle aria-hidden="true" className="animate-spin" /> : icon}
        {children}
      </button>
      {loading === undefined ? null : (
        <span role="status" className="sr-only">
          {busy ? (loadingLabel ?? t("loading.label")) : ""}
        </span>
      )}
    </>
  );
}
