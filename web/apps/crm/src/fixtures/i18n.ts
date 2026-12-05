// Dev-only visual fixture (not imported by the production entry, src/main.tsx): translations of the Médina
// preview page. Kept in locales/<locale>/fixture.json so the i18n completeness gate checks them too.
import type { LocaleResources } from "@alias/i18n";
import ar from "./locales/ar/fixture.json";
import en from "./locales/en/fixture.json";
import fr from "./locales/fr/fixture.json";

export const fixtureNamespace = "fixture";

export const fixtureResources: LocaleResources = {
  fr: { [fixtureNamespace]: fr },
  en: { [fixtureNamespace]: en },
  ar: { [fixtureNamespace]: ar },
};
