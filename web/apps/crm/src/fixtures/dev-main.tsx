// Dev-only entry (fixtures/dev.html, Vite dev server only): the real CRM app wired to the fake API of
// `@alias/api-client/fixtures` with synthetic data, so the screens run without the backend (T08). Every
// demo user signs in with the synthetic pass phrase `demoPassphrase`. Query parameters:
//   ?as=<login>   start signed in, e.g. sales.rep, read.only, multi.company, tenant.admin
//   ?latency=<ms> delay every answer (default 300) to see the loading states
//   ?lang=fr|en|ar
//   ?path=<app path> starting route (default /accounts)
// The app routes on the real paths, so the address bar leaves /fixtures/dev.html once the app starts:
// reloading then loads the production entry (no backend). Open /fixtures/dev.html again instead.
import { createFakeApi } from "@alias/api-client/fixtures";
import { createI18n, isSupportedLocale } from "@alias/i18n";
import { uiResources } from "@alias/ui";
import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { App } from "../App";
import { crmResources } from "../i18n";
import "../index.css";

const container = document.getElementById("root");
if (!container) {
  throw new Error("Missing #root element in fixtures/dev.html");
}

// Marker checked by scripts/check-dist.mjs: the production build must never contain the fixture.
document.documentElement.dataset["aliasDevFixture"] = "fake-api";

const params = new URLSearchParams(window.location.search);
const latency = Number(params.get("latency") ?? "300");
const fake = createFakeApi({ latencyMs: Number.isFinite(latency) && latency >= 0 ? latency : 300 });
const login = params.get("as");
if (login) fake.signIn(`${login}@demo.alias.example`);
const lang = params.get("lang") ?? "fr";
const start = params.get("path") ?? "/accounts";
window.history.replaceState(
  null,
  "",
  /^\/(?!\/)/.test(start) && !start.includes("\\") ? start : "/accounts",
);
const i18n = createI18n({
  locale: isSupportedLocale(lang) ? lang : "fr",
  resources: [uiResources, crmResources],
});

createRoot(container).render(
  <StrictMode>
    <App i18n={i18n} fetch={fake.fetch} />
  </StrictMode>,
);
