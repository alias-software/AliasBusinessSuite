import { useTranslation } from "@alias/i18n";
import { ChevronDown } from "lucide-react";
import type { Ref, SelectHTMLAttributes } from "react";
import { cn } from "../cn";
import { controlClassName } from "./Input";

export interface SelectOption {
  readonly value: string;
  /** Visible text (translated, or data such as a company name). */
  readonly label: string;
  readonly disabled?: boolean;
}

export interface SelectProps extends Omit<
  SelectHTMLAttributes<HTMLSelectElement>,
  "children" | "multiple"
> {
  readonly options: readonly SelectOption[];
  /** Text of the empty first option (default: the translated "Select…"); `false` for no empty option. */
  readonly placeholder?: string | false;
  readonly ref?: Ref<HTMLSelectElement>;
}

/**
 * Single-choice list. A styled native `<select>`: full keyboard support, native pickers on mobile and
 * correct behaviour in right-to-left layouts. Use inside `Field` for the label, hint and error.
 */
export function Select({ options, placeholder, className, ref, ...props }: SelectProps) {
  const { t } = useTranslation("ui");
  const emptyLabel = placeholder === false ? undefined : (placeholder ?? t("select.placeholder"));
  return (
    <div className="relative">
      <select
        ref={ref}
        className={cn(controlClassName, "appearance-none pe-9", className)}
        {...props}
      >
        {emptyLabel === undefined ? null : <option value="">{emptyLabel}</option>}
        {options.map((option) => (
          <option key={option.value} value={option.value} disabled={option.disabled}>
            {option.label}
          </option>
        ))}
      </select>
      <ChevronDown
        aria-hidden="true"
        className="pointer-events-none absolute inset-y-0 end-3 my-auto size-4 text-fg-muted"
      />
    </div>
  );
}
