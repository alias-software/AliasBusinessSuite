import { useTranslation } from "@alias/i18n";
import { CircleAlert, RotateCw } from "lucide-react";
import { Button } from "./Button";
import { StateMessage, type HeadingLevel } from "./StateMessage";

export interface ErrorStateProps {
  readonly title?: string;
  readonly description?: string;
  /** Retries the failed request; shows a "Try again" button. */
  readonly onRetry?: () => void;
  /** True while the retry runs (button busy). */
  readonly retrying?: boolean;
  /** Correlation id of the failed request (ADR-0008 problem details `traceId`), shown for support. */
  readonly reference?: string;
  readonly headingLevel?: HeadingLevel;
  readonly className?: string;
}

/** Error state of a view: announced as an alert, with retry and a support reference. */
export function ErrorState({
  title,
  description,
  onRetry,
  retrying = false,
  reference,
  headingLevel,
  className,
}: ErrorStateProps) {
  const { t } = useTranslation("ui");
  return (
    <StateMessage
      role="alert"
      tone="danger"
      icon={CircleAlert}
      title={title ?? t("error.title")}
      description={description ?? t("error.description")}
      action={
        onRetry ? (
          <Button
            variant="secondary"
            icon={<RotateCw aria-hidden="true" />}
            loading={retrying}
            onClick={onRetry}
          >
            {t("actions.retry")}
          </Button>
        ) : undefined
      }
      headingLevel={headingLevel}
      className={className}
    >
      {reference ? (
        <p className="text-xs text-fg-muted">{t("error.reference", { reference })}</p>
      ) : null}
    </StateMessage>
  );
}
