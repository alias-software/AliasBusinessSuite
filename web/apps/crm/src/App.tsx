import { I18nProvider, useTranslation, type I18nInstance } from "@alias/i18n";
import { AppShell, LanguageSwitcher, ToastProvider } from "@alias/ui";
import { useEffect } from "react";

function Home() {
  const { t } = useTranslation("crm");
  useEffect(() => {
    document.title = t("app.name");
  }, [t]);
  return (
    <AppShell headerEnd={<LanguageSwitcher />}>
      <div className="flex max-w-2xl flex-col gap-2">
        <h1 className="text-2xl font-semibold text-fg">{t("home.title")}</h1>
        <p className="text-fg-muted">{t("home.description")}</p>
      </div>
    </AppShell>
  );
}

export interface AppProps {
  readonly i18n: I18nInstance;
}

/**
 * CRM application root: translations (French by default, `<html lang dir>` kept in sync), notifications and
 * the application shell. Sign-in, company switching and the accounts screens arrive with T07b/T08.
 */
export function App({ i18n }: AppProps) {
  return (
    <I18nProvider i18n={i18n}>
      <ToastProvider>
        <Home />
      </ToastProvider>
    </I18nProvider>
  );
}
