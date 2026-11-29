import type { Locale } from "./locale";
import ar from "./locales/ar/common.json";
import en from "./locales/en/common.json";
import fr from "./locales/fr/common.json";

/** A tree of translation strings (one JSON namespace file). */
export interface TranslationTree {
  readonly [key: string]: string | TranslationTree;
}

/** Namespaced resources of one package or app: `{ fr: { ns: tree }, en: …, ar: … }`. */
export type LocaleResources = Readonly<Record<Locale, Readonly<Record<string, TranslationTree>>>>;

/** Namespace shared by every product: language names and validation messages (server message keys). */
export const commonNamespace = "common";

export const commonResources: LocaleResources = {
  fr: { [commonNamespace]: fr },
  en: { [commonNamespace]: en },
  ar: { [commonNamespace]: ar },
};
