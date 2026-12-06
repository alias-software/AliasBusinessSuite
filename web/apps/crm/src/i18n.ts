import type { LocaleResources } from "@alias/i18n";
import ar from "./locales/ar/crm.json";
import en from "./locales/en/crm.json";
import fr from "./locales/fr/crm.json";

/** i18n namespace of the CRM application. */
export const crmNamespace = "crm";

export const crmResources: LocaleResources = {
  fr: { [crmNamespace]: fr },
  en: { [crmNamespace]: en },
  ar: { [crmNamespace]: ar },
};
