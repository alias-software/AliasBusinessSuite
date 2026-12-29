import { createContext, useContext, useMemo } from "react";
import {
  formatAmount,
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

/**
 * `Intl` formatters bound to the current UI locale (numbers, MAD currency, dates). `amount` is the display
 * format of amounts ("4.862.300 MAD" in fr/ar, "4,862,300 MAD" in en; owner decisions D-26, D-28).
 */
export function useFormatters() {
  const { locale } = useLocale();
  return useMemo(
    () => ({
      number: (value: number, options?: Intl.NumberFormatOptions & FormatOptions) =>
        formatNumber(value, locale, options),
      currency: (amount: number, currency?: string, options?: FormatOptions) =>
        formatCurrency(amount, locale, currency, options),
      amount: (amount: number | string, currency?: string) =>
        formatAmount(amount, currency, locale),
      date: (value: DateInput, options?: Intl.DateTimeFormatOptions & FormatOptions) =>
        formatDate(value, locale, options),
      dateTime: (value: DateInput, options?: Intl.DateTimeFormatOptions & FormatOptions) =>
        formatDateTime(value, locale, options),
    }),
    [locale],
  );
}
