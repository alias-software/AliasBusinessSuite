import { useTranslation } from "@alias/i18n";
import { CircleAlert } from "lucide-react";
import { useId, type ReactNode } from "react";
import { cn } from "../cn";

/** Props to spread on the control inside a `Field`. */
export interface FieldControlProps {
  readonly id: string;
  readonly "aria-describedby"?: string;
  readonly "aria-invalid"?: true;
  readonly required?: boolean;
}

/** A validation message: an i18n key (server message keys such as `validation.required`) and its values. */
export interface FieldError {
  readonly key: string;
  readonly values?: Readonly<Record<string, string | number>>;
}

export interface FieldProps {
  /** Visible label (translated). */
  readonly label: string;
  /** Help text under the label (translated). */
  readonly hint?: string;
  /** Validation error; translated from the `common` namespace unless the key has a `ns:` prefix. */
  readonly error?: FieldError | undefined;
  readonly required?: boolean;
  /** Fixed id for the control (default: generated). */
  readonly id?: string;
  readonly className?: string;
  /** Renders the control with the ids and ARIA attributes that link it to the label, hint and error. */
  readonly children: (control: FieldControlProps) => ReactNode;
}

/** Label + control + hint + error, linked for assistive technology (WCAG 1.3.1, 3.3.1, 3.3.2). */
export function Field({
  label,
  hint,
  error,
  required = false,
  id,
  className,
  children,
}: FieldProps) {
  const { t } = useTranslation(["common", "ui"]);
  const generated = useId();
  const controlId = id ?? `field-${generated}`;
  const hintId = hint ? `${controlId}-hint` : undefined;
  const errorId = error ? `${controlId}-error` : undefined;
  const describedBy = [hintId, errorId].filter(Boolean).join(" ") || undefined;

  const control: FieldControlProps = {
    id: controlId,
    ...(describedBy ? { "aria-describedby": describedBy } : {}),
    ...(error ? { "aria-invalid": true as const } : {}),
    ...(required ? { required: true } : {}),
  };

  return (
    <div className={cn("flex flex-col gap-1.5", className)}>
      <label htmlFor={controlId} className="text-sm font-medium text-fg">
        {label}
        {required ? (
          // The control carries `required` (announced by screen readers); the asterisk is visual only.
          <span aria-hidden="true" className="ms-1 font-normal text-fg-muted">
            *
          </span>
        ) : null}
      </label>
      {hint ? (
        <p id={hintId} className="text-sm text-fg-muted">
          {hint}
        </p>
      ) : null}
      {children(control)}
      {error ? (
        <p id={errorId} className="flex items-start gap-1.5 text-sm font-medium text-danger-fg">
          <CircleAlert aria-hidden="true" className="mt-0.5 size-4 shrink-0" />
          <span>{t(error.key, { ...error.values })}</span>
        </p>
      ) : null}
    </div>
  );
}
