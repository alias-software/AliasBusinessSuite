import { intlLocale, type DigitStyle, type Locale } from "./locale";

/** Default currency of the suite (Moroccan dirham, ISO 4217). */
export const defaultCurrency = "MAD";

export interface FormatOptions {
  /** Digits for Arabic; ignored for French and English. Default: Latin digits (ADR-0009). */
  readonly digits?: DigitStyle;
}

type DateInput = Date | number | string;

const numberFormats = new Map<string, Intl.NumberFormat>();
const dateFormats = new Map<string, Intl.DateTimeFormat>();

function numberFormat(locale: string, options: Intl.NumberFormatOptions): Intl.NumberFormat {
  const key = `${locale}|${JSON.stringify(options)}`;
  let format = numberFormats.get(key);
  if (!format) {
    format = new Intl.NumberFormat(locale, options);
    numberFormats.set(key, format);
  }
  return format;
}

function dateFormat(locale: string, options: Intl.DateTimeFormatOptions): Intl.DateTimeFormat {
  const key = `${locale}|${JSON.stringify(options)}`;
  let format = dateFormats.get(key);
  if (!format) {
    format = new Intl.DateTimeFormat(locale, options);
    dateFormats.set(key, format);
  }
  return format;
}

function toDate(value: DateInput): Date {
  const date = value instanceof Date ? value : new Date(value);
  if (Number.isNaN(date.getTime())) {
    throw new RangeError(`Invalid date: ${String(value)}`);
  }
  return date;
}

/** Formats a number for the UI locale (grouping and decimal separators follow the locale). */
export function formatNumber(
  value: number,
  locale: Locale,
  options: Intl.NumberFormatOptions & FormatOptions = {},
): string {
  const { digits, ...intl } = options;
  return numberFormat(intlLocale(locale, digits), intl).format(value);
}

/** Formats an amount of money; MAD unless another ISO 4217 currency is given. */
export function formatCurrency(
  amount: number,
  locale: Locale,
  currency: string = defaultCurrency,
  options: Omit<Intl.NumberFormatOptions, "style" | "currency"> & FormatOptions = {},
): string {
  const { digits, ...intl } = options;
  return numberFormat(intlLocale(locale, digits), { ...intl, style: "currency", currency }).format(
    amount,
  );
}

/** Formats a calendar date (default: medium date style). */
export function formatDate(
  value: DateInput,
  locale: Locale,
  options: Intl.DateTimeFormatOptions & FormatOptions = { dateStyle: "medium" },
): string {
  const { digits, ...intl } = options;
  return dateFormat(intlLocale(locale, digits), intl).format(toDate(value));
}

/** Formats a date and time (default: medium date, short time). */
export function formatDateTime(
  value: DateInput,
  locale: Locale,
  options: Intl.DateTimeFormatOptions & FormatOptions = { dateStyle: "medium", timeStyle: "short" },
): string {
  return formatDate(value, locale, options);
}
