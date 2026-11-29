/** Locales supported by every ALIAS product (ADR-0009). French is the default. */
export const supportedLocales = ["fr", "en", "ar"] as const;

export type Locale = (typeof supportedLocales)[number];

export type TextDirection = "ltr" | "rtl";

export const defaultLocale: Locale = "fr";

const rightToLeftLocales: ReadonlySet<Locale> = new Set<Locale>(["ar"]);

export function isSupportedLocale(value: string): value is Locale {
  return (supportedLocales as readonly string[]).includes(value);
}

/** Text direction for the `<html dir>` attribute of a locale. */
export function textDirection(locale: Locale): TextDirection {
  return rightToLeftLocales.has(locale) ? "rtl" : "ltr";
}

/** Digits used in formatted numbers and dates. ADR-0009: Latin digits in the Arabic UI by default. */
export type DigitStyle = "latn" | "arab";

const intlBaseLocales: Readonly<Record<Locale, string>> = { fr: "fr-MA", en: "en", ar: "ar-MA" };

/**
 * BCP 47 tag used with `Intl` for a UI locale (ADR-0009: fr-MA, en, ar-MA), with an explicit numbering
 * system so the digits do not depend on the browser's CLDR defaults.
 */
export function intlLocale(locale: Locale, digits: DigitStyle = "latn"): string {
  return `${intlBaseLocales[locale]}-u-nu-${locale === "ar" ? digits : "latn"}`;
}
