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

// Display format of amounts (owner decisions D-26, D-28): "4.862.300,50 MAD" in French and Arabic,
// "4,862,300.50 MAD" in English — the ISO code after the amount and Latin digits everywhere. The digits and
// the grouping positions come from Intl (`en` with Latin digits groups every three digits, in every ICU
// version); the separators are set here per locale, so the string does not depend on the CLDR data of the
// runtime (e.g. the narrow no-break space of fr-FR or the "د.م." symbol of ar-MA).
const amountSeparators: Readonly<
  Record<Locale, { readonly group: string; readonly decimal: string }>
> = {
  fr: { group: ".", decimal: "," },
  ar: { group: ".", decimal: "," },
  en: { group: ",", decimal: "." },
};
const currencyCode = /^[A-Z]{3}$/;

/**
 * Formats an amount for display (owner decisions D-26, D-28): Latin digits, thousands grouped, the ISO 4217
 * code after a space, no decimals for a whole amount and two decimals otherwise — "4.862.300 MAD" /
 * "4.862.300,50 MAD" in French and Arabic, "4,862,300 MAD" / "4,862,300.50 MAD" in English. Negative
 * amounts start with "-". In right-to-left text, render it isolated left-to-right (`Amount` in @alias/ui).
 *
 * The input must already be an amount in centimes precision (a decimal value from the API, rounded to the
 * hundredth). Binary floating point cannot represent most half-centimes exactly, so a value such as
 * `1.005` is not rounded "half up" here: do money arithmetic on the server or in integer centimes.
 *
 * @throws RangeError for a non-finite amount, an amount too large for centimes, an invalid currency code
 * or an unsupported locale.
 */
export function formatAmount(
  amount: number,
  currency: string = defaultCurrency,
  locale: Locale = "fr",
): string {
  if (!Number.isFinite(amount)) throw new RangeError(`Invalid amount: ${String(amount)}`);
  if (!currencyCode.test(currency)) throw new RangeError(`Invalid currency code: ${currency}`);
  const hundredths = Math.round(Math.abs(amount) * 100);
  if (!Number.isFinite(hundredths)) throw new RangeError(`Amount too large: ${String(amount)}`);
  const decimals = hundredths % 100 === 0 ? 0 : 2;
  // Runtime guard (review R4-N3): callers outside TypeScript, or a locale string cast from storage.
  if (!Object.hasOwn(amountSeparators, locale)) {
    throw new RangeError(`Unsupported locale: ${locale}`);
  }
  const separators = amountSeparators[locale];
  const digits = numberFormat("en-u-nu-latn", {
    useGrouping: true,
    minimumFractionDigits: decimals,
    maximumFractionDigits: decimals,
  })
    .formatToParts(hundredths / 100)
    .map((part) =>
      part.type === "group"
        ? separators.group
        : part.type === "decimal"
          ? separators.decimal
          : part.value,
    )
    .join("");
  return `${amount < 0 && hundredths > 0 ? "-" : ""}${digits} ${currency}`;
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
