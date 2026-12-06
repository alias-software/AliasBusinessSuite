import { useTranslation } from "@alias/i18n";
import * as CheckboxPrimitive from "@radix-ui/react-checkbox";
import { Check, CircleAlert, Minus } from "lucide-react";
import { useId, type Ref } from "react";
import { cn } from "../cn";
import type { FieldError } from "./Field";

export interface CheckboxProps extends Omit<
  CheckboxPrimitive.CheckboxProps,
  "children" | "asChild"
> {
  /** Visible label (translated). */
  readonly label: string;
  /** Optional help text under the label. */
  readonly description?: string;
  /** Validation error (i18n key + values, as in `Field`), e.g. a consent that must be given. */
  readonly error?: FieldError | undefined;
  readonly ref?: Ref<HTMLButtonElement>;
}

/**
 * Checkbox with a visible, clickable label (supports the indeterminate state). The control is a 24 px
 * target (WCAG 2.5.8) around a 20 px box; description, error and any `aria-describedby` passed in are all
 * linked to it.
 */
export function Checkbox({
  label,
  description,
  error,
  id,
  className,
  ref,
  "aria-describedby": describedByProp,
  ...props
}: CheckboxProps) {
  const { t } = useTranslation(["common", "ui"]);
  const generated = useId();
  const controlId = id ?? `checkbox-${generated}`;
  const descriptionId = description ? `${controlId}-description` : undefined;
  const errorId = error ? `${controlId}-error` : undefined;
  const describedBy =
    [describedByProp, descriptionId, errorId].filter(Boolean).join(" ") || undefined;
  return (
    <div className={cn("flex items-start gap-2", className)}>
      <CheckboxPrimitive.Root
        ref={ref}
        id={controlId}
        aria-describedby={describedBy}
        aria-invalid={error ? true : undefined}
        className="peer group flex size-6 shrink-0 items-center justify-center rounded-control disabled:cursor-not-allowed disabled:opacity-60"
        {...props}
      >
        <span
          aria-hidden="true"
          className={cn(
            "flex size-5 items-center justify-center rounded-control border border-border-input bg-surface text-on-action",
            "group-data-[state=checked]:border-action group-data-[state=checked]:bg-action",
            "group-data-[state=indeterminate]:border-action group-data-[state=indeterminate]:bg-action",
            "group-aria-invalid:border-2 group-aria-invalid:border-danger-fg",
          )}
        >
          {/* Both icons are rendered; Radix's data-state picks one, so controlled and uncontrolled
              (`defaultChecked="indeterminate"`) indeterminate states show the dash (review N-6). */}
          <CheckboxPrimitive.Indicator className="contents">
            <Check className="size-3.5 group-data-[state=indeterminate]:hidden" strokeWidth={3} />
            <Minus
              className="hidden size-3.5 group-data-[state=indeterminate]:block"
              strokeWidth={3}
            />
          </CheckboxPrimitive.Indicator>
        </span>
      </CheckboxPrimitive.Root>
      <div className="flex flex-col gap-0.5 pt-0.5 peer-disabled:opacity-60">
        <label htmlFor={controlId} className="text-sm font-medium text-fg">
          {label}
        </label>
        {description ? (
          <p id={descriptionId} className="text-sm text-fg-muted">
            {description}
          </p>
        ) : null}
        {error ? (
          <p id={errorId} className="flex items-start gap-1.5 text-sm font-medium text-danger-fg">
            <CircleAlert aria-hidden="true" className="mt-0.5 size-4 shrink-0" />
            <span>{t(error.key, { ...error.values })}</span>
          </p>
        ) : null}
      </div>
    </div>
  );
}
