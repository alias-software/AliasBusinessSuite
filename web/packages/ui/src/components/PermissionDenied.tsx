import { useTranslation } from "@alias/i18n";
import { ShieldX } from "lucide-react";
import type { ReactNode } from "react";
import { StateMessage, type HeadingLevel } from "./StateMessage";

export interface PermissionDeniedProps {
  readonly title?: string;
  readonly description?: string;
  /** Optional way out, e.g. a link back to the home page. */
  readonly action?: ReactNode;
  readonly headingLevel?: HeadingLevel;
  readonly className?: string;
}

/** Shown when the API answers 403 or the user's role lacks the permission (never reveals the data). */
export function PermissionDenied({
  title,
  description,
  action,
  headingLevel,
  className,
}: PermissionDeniedProps) {
  const { t } = useTranslation("ui");
  return (
    <StateMessage
      tone="warning"
      icon={ShieldX}
      title={title ?? t("permissionDenied.title")}
      description={description ?? t("permissionDenied.description")}
      action={action}
      headingLevel={headingLevel}
      className={className}
    />
  );
}
