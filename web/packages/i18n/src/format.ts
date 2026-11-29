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

// A calendar date without time ("2026-11-28") is parsed by `Date` as UTC midnight; formatting it in the
// browser time zone would show the previous day west of Greenwich. Such values are formatted in UTC.
const dateOnly = /^\d{4}-\d{2}-\d{2}$/;

function toDate(value: DateInput): Date {
  const date = value instanceof Date ? value : new Date(value);
  if (Number.isNaN(date.getTime())) {
    throw new RangeError(`Invalid date: ${String(value)}`);
  }
  return date;
}

// Options that select date/time components; when none is given the default style applies. `dateStyle`
// and `timeStyle` cannot be combined with them (Intl throws), so defaults are only added when absent.
const componentOptions = [
  "dateStyle",
  "timeStyle",
  "weekday",
  "era",
  "year",
  "month",
  "day",
  "dayPeriod",
  "hour",
  "minute",
  "second",
  "fractionalSecondDigits",
  "timeZoneName",
] as const;

function withDefaults(
  options: Intl.DateTimeFormatOptions,
  defaults: Intl.DateTimeFormatOptions,
  value: DateInput,
): Intl.DateTimeFormatOptions {
  const hasComponents = componentOptions.some((key) => options[key] !== undefined);
  const merged = hasComponents ? { ...options } : { ...defaults, ...options };
  if (merged.timeZone === undefined && typeof value === "string" && dateOnly.test(value)) {
    merged.timeZone = "UTC";
  }
  return merged;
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

function format(
  value: DateInput,
  locale: Locale,
  options: Intl.DateTimeFormatOptions & FormatOptions,
  defaults: Intl.DateTimeFormatOptions,
): string {
  const { digits, ...intl } = options;
  return dateFormat(intlLocale(locale, digits), withDefaults(intl, defaults, value)).format(
    toDate(value),
  );
}

/**
 * Formats a calendar date. Default: medium date style, kept when only `digits` or `timeZone` is given.
 * A date-only ISO string ("2026-11-28") is formatted in UTC so it never shifts by a day.
 */
export function formatDate(
  value: DateInput,
  locale: Locale,
  options: Intl.DateTimeFormatOptions & FormatOptions = {},
): string {
  return format(value, locale, options, { dateStyle: "medium" });
}

/** Formats a date and time (default: medium date, short time; same merging rules as `formatDate`). */
export function formatDateTime(
  value: DateInput,
  locale: Locale,
  options: Intl.DateTimeFormatOptions & FormatOptions = {},
): string {
  return format(value, locale, options, { dateStyle: "medium", timeStyle: "short" });
}
