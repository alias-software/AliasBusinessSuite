import { I18nProvider, useTranslation, type I18nInstance } from "@alias/i18n";
import {
  AppShell,
  DensityProvider,
  LanguageSwitcher,
  PageHeader,
  ToastProvider,
  UserMenu,
} from "@alias/ui";
import { useEffect } from "react";

function Home() {
  const { t } = useTranslation("crm");
  useEffect(() => {
    document.title = t("app.name");
  }, [t]);
  return (
    <AppShell
      productName={t("app.product")}
      headerEnd={
        <>
          <LanguageSwitcher />
          <UserMenu />
        </>
      }
    >
      <PageHeader
        title={t("home.title")}
        description={t("home.description")}
        className="md:max-w-2xl"
      />
    </AppShell>
  );
}

export interface AppProps {
  readonly i18n: I18nInstance;
}

/**
 * CRM application root: translations (French by default, `<html lang dir>` kept in sync), the display
 * density (comfortable by default, compact on request — remembered in this browser until sign-in brings a
 * user id, T07b), notifications and the application shell. Sign-in, company switching and the accounts
 * screens arrive with T07b/T08.
 */
export function App({ i18n }: AppProps) {
  return (
    <I18nProvider i18n={i18n}>
      <DensityProvider>
        <ToastProvider>
          <Home />
        </ToastProvider>
      </DensityProvider>
    </I18nProvider>
  );
}
