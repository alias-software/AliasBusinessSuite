import { useCallback, useEffect, useMemo, useSyncExternalStore, type ReactNode } from "react";
import { I18nextProvider } from "react-i18next";
import { LocaleContext, type LocaleContextValue } from "./context";
import type { I18nInstance } from "./createI18n";
import { defaultLocale, isSupportedLocale, textDirection, type Locale } from "./locale";

export interface I18nProviderProps {
  readonly i18n: I18nInstance;
  /** Keep `<html lang dir>` in sync with the locale (default true; right-to-left for Arabic). */
  readonly syncDocument?: boolean;
  readonly children: ReactNode;
}

function currentLocale(i18n: I18nInstance): Locale {
  const language = i18n.resolvedLanguage ?? i18n.language;
  return isSupportedLocale(language) ? language : defaultLocale;
}

/** Provides translations, the current locale and its text direction to the tree. */
export function I18nProvider({ i18n, syncDocument = true, children }: I18nProviderProps) {
  const subscribe = useCallback(
    (onChange: () => void) => {
      i18n.on("languageChanged", onChange);
      return () => {
        i18n.off("languageChanged", onChange);
      };
    },
    [i18n],
  );
  const getSnapshot = useCallback(() => currentLocale(i18n), [i18n]);
  const locale = useSyncExternalStore(subscribe, getSnapshot, getSnapshot);
  const direction = textDirection(locale);

  useEffect(() => {
    if (!syncDocument) return;
    document.documentElement.lang = locale;
    document.documentElement.dir = direction;
  }, [syncDocument, locale, direction]);

  const value = useMemo<LocaleContextValue>(
    () => ({
      locale,
      direction,
      setLocale: async (next: Locale) => {
        await i18n.changeLanguage(next);
      },
    }),
    [i18n, locale, direction],
  );

  return (
    <I18nextProvider i18n={i18n}>
      <LocaleContext.Provider value={value}>{children}</LocaleContext.Provider>
    </I18nextProvider>
  );
}
