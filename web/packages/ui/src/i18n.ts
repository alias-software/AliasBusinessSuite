import type { LocaleResources } from "@alias/i18n";
import ar from "./locales/ar/ui.json";
import en from "./locales/en/ui.json";
import fr from "./locales/fr/ui.json";

/** i18n namespace of the shared UI components. */
export const uiNamespace = "ui";

/** fr/en/ar resources of the UI components; pass them to `createI18n({ resources: [uiResources, …] })`. */
export const uiResources: LocaleResources = {
  fr: { [uiNamespace]: fr },
  en: { [uiNamespace]: en },
  ar: { [uiNamespace]: ar },
};
