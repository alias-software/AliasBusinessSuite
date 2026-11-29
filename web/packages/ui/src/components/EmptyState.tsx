import { useTranslation } from "@alias/i18n";
import { Inbox, type LucideIcon } from "lucide-react";
import type { ReactNode } from "react";
import { StateMessage, type HeadingLevel } from "./StateMessage";

export interface EmptyStateProps {
  /** Title (translated); default "Nothing to show yet". */
  readonly title?: string;
  readonly description?: string;
  readonly icon?: LucideIcon;
  /** Primary next step, e.g. a "Create" button the user is allowed to use. */
  readonly action?: ReactNode;
  readonly headingLevel?: HeadingLevel;
  readonly className?: string;
}

/** Empty state of a list or view, with an optional next step. */
export function EmptyState({
  title,
  description,
  icon = Inbox,
  action,
  headingLevel,
  className,
}: EmptyStateProps) {
  const { t } = useTranslation("ui");
  return (
    <StateMessage
      role="status"
      icon={icon}
      title={title ?? t("empty.title")}
      description={description ?? (title ? undefined : t("empty.description"))}
      action={action}
      headingLevel={headingLevel}
      className={className}
    />
  );
}
