import { createI18n } from "@alias/i18n";
import { uiResources } from "@alias/ui";
import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { App } from "./App";
import { crmResources } from "./i18n";
import "./index.css";

const container = document.getElementById("root");
if (!container) {
  throw new Error("Missing #root element in index.html");
}

// French by default (ADR-0009); the language switcher changes it for the session.
const i18n = createI18n({ resources: [uiResources, crmResources] });

createRoot(container).render(
  <StrictMode>
    <App i18n={i18n} />
  </StrictMode>,
);
