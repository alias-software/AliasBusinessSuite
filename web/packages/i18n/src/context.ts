import { createContext, useContext, useMemo } from "react";
import {
  formatCurrency,
  formatDate,
  formatDateTime,
  formatNumber,
  type FormatOptions,
} from "./format";
import type { Locale, TextDirection } from "./locale";

export interface LocaleContextValue {
  readonly locale: Locale;
  readonly direction: TextDirection;
  readonly setLocale: (locale: Locale) => Promise<void>;
}

export const LocaleContext = createContext<LocaleContextValue | undefined>(undefined);

/** Current UI locale, its text direction and a setter (inside `I18nProvider`). */
export function useLocale(): LocaleContextValue {
  const value = useContext(LocaleContext);
  if (!value) {
    throw new Error("useLocale must be used inside <I18nProvider>.");
  }
  return value;
}

type DateInput = Date | number | string;

/** `Intl` formatters bound to the current UI locale (numbers, MAD currency, dates). */
export function useFormatters() {
  const { locale } = useLocale();
  return useMemo(
    () => ({
      number: (value: number, options?: Intl.NumberFormatOptions & FormatOptions) =>
        formatNumber(value, locale, options),
      currency: (amount: number, currency?: string, options?: FormatOptions) =>
        formatCurrency(amount, locale, currency, options),
      date: (value: DateInput, options?: Intl.DateTimeFormatOptions & FormatOptions) =>
        formatDate(value, locale, options),
      dateTime: (value: DateInput, options?: Intl.DateTimeFormatOptions & FormatOptions) =>
        formatDateTime(value, locale, options),
    }),
    [locale],
  );
}
