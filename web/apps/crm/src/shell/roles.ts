import { knownRoles, type Membership } from "@alias/api-client";
import { useTranslation } from "@alias/i18n";
import { useCallback } from "react";

const translatedRoles = new Set<string>(knownRoles);

/** "Commercial", or the role name as sent for a role this version does not know. */
export function useRoleLabel(): (membership: Membership | undefined) => string | undefined {
  const { t } = useTranslation("crm");
  return useCallback(
    (membership) => {
      const label = membership?.roles
        .map((role) => (translatedRoles.has(role) ? t(`roles.${role}`) : role))
        .join(", ");
      return label === "" ? undefined : label;
    },
    [t],
  );
}
