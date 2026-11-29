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
