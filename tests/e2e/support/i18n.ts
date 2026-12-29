import type { Page } from "@playwright/test";
import arCrm from "../../../web/apps/crm/src/locales/ar/crm.json" with { type: "json" };
import enCrm from "../../../web/apps/crm/src/locales/en/crm.json" with { type: "json" };
import frCrm from "../../../web/apps/crm/src/locales/fr/crm.json" with { type: "json" };
import arCommon from "../../../web/packages/i18n/src/locales/ar/common.json" with { type: "json" };
import enCommon from "../../../web/packages/i18n/src/locales/en/common.json" with { type: "json" };
import frCommon from "../../../web/packages/i18n/src/locales/fr/common.json" with { type: "json" };
import arUi from "../../../web/packages/ui/src/locales/ar/ui.json" with { type: "json" };
import enUi from "../../../web/packages/ui/src/locales/en/ui.json" with { type: "json" };
import frUi from "../../../web/packages/ui/src/locales/fr/ui.json" with { type: "json" };

export type Locale = "fr" | "en" | "ar";
export const locales: readonly Locale[] = ["fr", "en", "ar"];

/** The product's own translations. That the default is French is checked with literal French text. */
export const texts = {
  fr: { crm: frCrm, ui: frUi, common: frCommon },
  en: { crm: enCrm, ui: enUi, common: enCommon },
  ar: { crm: arCrm, ui: arUi, common: arCommon },
};
export type Texts = (typeof texts)[Locale];

export const directionOf = (locale: Locale) => (locale === "ar" ? "rtl" : "ltr");

/** A user's value as the app shows it inside a sentence: between U+2068 and U+2069 (T09b). */
export const isolated = (value: string) => `\u2068${value}\u2069`;

export function fill(template: string, values: Readonly<Record<string, string>>): string {
  return template.replace(/\{\{(\w+)\}\}/g, (_, name: string) => {
    const value = values[name];
    if (value === undefined) throw new Error(`No value for {{${name}}}`);
    return value;
  });
}

/** Changes the language with the menu, like a user. The app always starts in French. */
export async function switchLanguage(page: Page, from: Locale, to: Locale): Promise<void> {
  if (from === to) return;
  const { ui, common } = texts[from];
  await page
    .getByRole("button", { name: fill(ui.language.change, { language: common.locale[from] }) })
    .click();
  await page.getByRole("menuitemradio", { name: common.locale[to] }).click();
  await page.locator(`html[lang="${to}"][dir="${directionOf(to)}"]`).waitFor();
}
