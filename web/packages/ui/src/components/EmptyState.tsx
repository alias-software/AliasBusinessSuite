import { useTranslation } from "@alias/i18n";
import { Inbox, type LucideIcon } from "lucide-react";
import { useEffect, type ReactNode } from "react";
import { useAnnounce } from "./announcer-context";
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
  /**
   * Announce the title in the app's live region when the state appears as the result of a user action
   * (e.g. a search with no result). Default false: an empty page on first load is read normally.
   */
  readonly announce?: boolean;
}

/** Empty state of a list or view, with an optional next step. */
export function EmptyState({
  title,
  description,
  icon = Inbox,
  action,
  headingLevel,
  className,
  announce: announceOnMount = false,
}: EmptyStateProps) {
  const { t } = useTranslation("ui");
  const announce = useAnnounce();
  const heading = title ?? t("empty.title");
  useEffect(() => {
    if (announceOnMount) announce?.(heading);
  }, [announceOnMount, announce, heading]);
  return (
    <StateMessage
      icon={icon}
      title={heading}
      description={description ?? (title ? undefined : t("empty.description"))}
      action={action}
      headingLevel={headingLevel}
      className={className}
    />
  );
}
