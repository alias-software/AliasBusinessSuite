import i18next, { type i18n as I18nInstance } from "i18next";
import { initReactI18next } from "react-i18next";
import { defaultLocale, supportedLocales, type Locale } from "./locale";
import {
  commonNamespace,
  commonResources,
  type LocaleResources,
  type TranslationTree,
} from "./resources";

export type { I18nInstance };

export interface CreateI18nOptions {
  /** Initial locale; French by default (ADR-0009). */
  readonly locale?: Locale;
  /** Namespaced resources of the packages and the app (the common namespace is always included). */
  readonly resources?: readonly LocaleResources[];
  /** Called for every key that is missing in every locale (tests fail on it). */
  readonly onMissingKey?: (locale: string, namespace: string, key: string) => void;
}

type MergedResources = Record<Locale, Record<string, TranslationTree>>;

function mergeResources(bundles: readonly LocaleResources[]): MergedResources {
  const merged: MergedResources = { fr: {}, en: {}, ar: {} };
  for (const locale of supportedLocales) {
    const target = merged[locale];
    for (const bundle of bundles) {
      for (const [namespace, tree] of Object.entries(bundle[locale])) {
        if (namespace in target) {
          throw new Error(`i18n namespace "${namespace}" is defined twice for locale "${locale}".`);
        }
        target[namespace] = tree;
      }
    }
  }
  return merged;
}

/**
 * Creates an isolated i18next instance (one per application root or test) with every namespace bundled,
 * so translations are available synchronously and work offline and on-premises.
 */
export function createI18n(options: CreateI18nOptions = {}): I18nInstance {
  const { locale = defaultLocale, resources = [], onMissingKey } = options;
  const merged = mergeResources([commonResources, ...resources]);

  const instance = i18next.createInstance();
  void instance.use(initReactI18next).init({
    lng: locale,
    fallbackLng: defaultLocale,
    supportedLngs: [...supportedLocales],
    resources: merged,
    ns: Object.keys(merged[defaultLocale]),
    defaultNS: commonNamespace,
    // React escapes rendered text; escaping here as well would show HTML entities.
    interpolation: { escapeValue: false },
    initAsync: false,
    returnNull: false,
    returnEmptyString: false,
    saveMissing: onMissingKey !== undefined,
    missingKeyHandler: onMissingKey
      ? (locales, namespace, key) => {
          for (const missingLocale of locales) onMissingKey(missingLocale, namespace, key);
        }
      : false,
    react: { useSuspense: false },
  });
  return instance;
}
