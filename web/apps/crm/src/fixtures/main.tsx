// Dev-only entry of the Médina visual fixture (fixtures/medina.html, Vite dev server only). Query parameters
// select the screenshot variant: ?lang=fr|en|ar (default fr) and ?density=comfortable|compact.
import { createI18n, I18nProvider, isSupportedLocale } from "@alias/i18n";
import { DensityProvider, PageScrollLock, ToastProvider, uiResources } from "@alias/ui";
import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { crmResources } from "../i18n";
import "./fixture.css";
import { fixtureResources } from "./i18n";
import { MedinaPreview } from "./MedinaPreview";

const container = document.getElementById("root");
if (!container) {
  throw new Error("Missing #root element in fixtures/medina.html");
}

// Marker checked by scripts/check-dist.mjs: the production build must never contain the fixture.
document.documentElement.dataset["aliasDevFixture"] = "medina";

const params = new URLSearchParams(window.location.search);
const lang = params.get("lang") ?? "fr";
const density = params.get("density") === "compact" ? "compact" : "comfortable";
const i18n = createI18n({
  locale: isSupportedLocale(lang) ? lang : "fr",
  resources: [uiResources, crmResources, fixtureResources],
});

createRoot(container).render(
  <StrictMode>
    <I18nProvider i18n={i18n}>
      <PageScrollLock />
      <DensityProvider userId="fixture-preview" defaultDensity={density}>
        <ToastProvider>
          <MedinaPreview />
        </ToastProvider>
      </DensityProvider>
    </I18nProvider>
  </StrictMode>,
);
