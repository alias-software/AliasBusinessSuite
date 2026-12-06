import { countryCodes } from "@alias/api-client";
import { intlLocale, useLocale } from "@alias/i18n";
import type { SelectOption } from "@alias/ui";
import { useMemo } from "react";

// Country names come from Intl.DisplayNames in the active locale (no translated list to maintain).

/**
 * Not offered in the picker: "EH" (Western Sahara) is listed separately by ISO 3166-1, which conflicts
 * with how Moroccan businesses address it. Pending the product owner's decision (T08 handover); an account
 * that carries the code still displays it.
 */
const hiddenFromPicker = new Set(["EH"]);

function displayNames(locale: ReturnType<typeof useLocale>["locale"]) {
  try {
    return new Intl.DisplayNames([intlLocale(locale)], { type: "region", fallback: "code" });
  } catch {
    return undefined;
  }
}

/** `MA` → "Maroc" / "Morocco" / "المغرب" (the code itself if the runtime has no name). */
export function useCountryName(): (code: string) => string {
  const { locale } = useLocale();
  return useMemo(() => {
    const names = displayNames(locale);
    return (code: string) => names?.of(code) ?? code;
  }, [locale]);
}

/** Options of the country picker, sorted by name in the active locale. */
export function useCountryOptions(): readonly SelectOption[] {
  const { locale } = useLocale();
  return useMemo(() => {
    const names = displayNames(locale);
    const collator = new Intl.Collator(intlLocale(locale));
    return countryCodes
      .filter((code) => !hiddenFromPicker.has(code))
      .map((code) => ({ value: code, label: names?.of(code) ?? code }))
      .sort((a, b) => collator.compare(a.label, b.label));
  }, [locale]);
}
