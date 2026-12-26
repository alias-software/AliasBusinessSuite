import { isolateText, useTranslation } from "@alias/i18n";
import {
  AppShell,
  CompanySwitcher,
  LanguageSwitcher,
  UserMenu,
  useToast,
  type CompanyOption,
  type NavigationItem,
} from "@alias/ui";
import { Building2 } from "lucide-react";
import { useMemo, type ReactNode } from "react";
import { paths, useRouter } from "../routes";
import { useSession } from "../session/session-context";
import { useRoleLabel } from "./roles";

/**
 * CRM frame: the AppShell with the accounts navigation, the company switcher (active company of every
 * request), the language switcher and the user menu (display preferences, sign out).
 */
export function CrmShell({ children }: { readonly children: ReactNode }) {
  const { t } = useTranslation("crm");
  const toast = useToast();
  const { route, navigate } = useRouter();
  const { state, activeCompany, selectCompany, signOut } = useSession();
  const roleLabel = useRoleLabel();
  const me = state.status === "signed-in" ? state.me : undefined;

  const navigation = useMemo<readonly NavigationItem[]>(
    () => [
      {
        id: "accounts",
        label: t("nav.accounts"),
        href: paths.accounts,
        icon: Building2,
        current:
          route.name === "accounts" || route.name === "account" || route.name === "account-new",
      },
    ],
    [t, route.name],
  );

  const companies = useMemo<readonly CompanyOption[]>(
    () =>
      (me?.memberships ?? []).map((membership) => {
        const detail = roleLabel(membership);
        return {
          id: membership.companyId,
          name: membership.companyName,
          ...(detail ? { detail } : {}),
        };
      }),
    [me, roleLabel],
  );

  const detail = roleLabel(activeCompany);
  return (
    <AppShell
      productName={t("app.product")}
      homeHref={paths.accounts}
      navigation={navigation}
      onNavigate={(item, event) => {
        if (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
        event.preventDefault();
        navigate(item.href);
      }}
      headerEnd={
        <>
          <CompanySwitcher
            companies={companies}
            currentId={activeCompany?.companyId}
            onSelect={(companyId) => {
              const next = me?.memberships.find((membership) => membership.companyId === companyId);
              selectCompany(companyId);
              // An open record or form belongs to the previous company.
              navigate(paths.accounts);
              if (next) {
                toast.show({
                  tone: "info",
                  title: t("company.switched", { company: isolateText(next.companyName) }),
                });
              }
            }}
          />
          <LanguageSwitcher />
          {me ? (
            <UserMenu
              user={{ name: me.user.displayName, ...(detail ? { detail } : {}) }}
              onSignOut={() => {
                signOut().then(
                  () => {
                    navigate(paths.accounts, { replace: true });
                  },
                  () => {
                    toast.show({ tone: "danger", title: t("session.signOutFailed") });
                  },
                );
              }}
            />
          ) : null}
        </>
      }
    >
      {children}
    </AppShell>
  );
}
