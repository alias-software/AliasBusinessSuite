import * as CheckboxPrimitive from "@radix-ui/react-checkbox";
import { Check, Minus } from "lucide-react";
import { useId, type Ref } from "react";
import { cn } from "../cn";

export interface CheckboxProps extends Omit<
  CheckboxPrimitive.CheckboxProps,
  "children" | "asChild"
> {
  /** Visible label (translated). */
  readonly label: string;
  /** Optional help text under the label. */
  readonly description?: string;
  readonly ref?: Ref<HTMLButtonElement>;
}

/** Checkbox with a visible, clickable label (supports the indeterminate state). */
export function Checkbox({ label, description, id, className, ref, ...props }: CheckboxProps) {
  const generated = useId();
  const controlId = id ?? `checkbox-${generated}`;
  const descriptionId = description ? `${controlId}-description` : undefined;
  return (
    <div className={cn("flex items-start gap-2.5", className)}>
      <CheckboxPrimitive.Root
        ref={ref}
        id={controlId}
        aria-describedby={descriptionId}
        className={cn(
          "peer mt-0.5 flex size-5 shrink-0 items-center justify-center rounded-control border border-border-input bg-surface text-on-action",
          "data-[state=checked]:border-action data-[state=checked]:bg-action",
          "data-[state=indeterminate]:border-action data-[state=indeterminate]:bg-action",
          "disabled:cursor-not-allowed disabled:opacity-60",
        )}
        {...props}
      >
        <CheckboxPrimitive.Indicator>
          {props.checked === "indeterminate" ? (
            <Minus aria-hidden="true" className="size-3.5" strokeWidth={3} />
          ) : (
            <Check aria-hidden="true" className="size-3.5" strokeWidth={3} />
          )}
        </CheckboxPrimitive.Indicator>
      </CheckboxPrimitive.Root>
      <div className="flex flex-col gap-0.5 peer-disabled:opacity-60">
        <label htmlFor={controlId} className="text-sm font-medium text-fg">
          {label}
        </label>
        {description ? (
          <p id={descriptionId} className="text-sm text-fg-muted">
            {description}
          </p>
        ) : null}
      </div>
    </div>
  );
}
