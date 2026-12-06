import { createI18n, I18nProvider, type Locale } from "@alias/i18n";
import { DensityProvider, uiResources } from "@alias/ui";
import { render, screen, within } from "@testing-library/react";
import axe from "axe-core";
import { describe, expect, it } from "vitest";
import { crmResources } from "../i18n";
import { fixtureResources } from "./i18n";
import { MedinaPreview } from "./MedinaPreview";

function renderPreview(locale: Locale) {
  const i18n = createI18n({
    locale,
    resources: [uiResources, crmResources, fixtureResources],
    onMissingKey: (missingLocale, namespace, key) => {
      throw new Error(`Missing translation ${missingLocale}:${namespace}:${key}`);
    },
  });
  return render(
    <I18nProvider i18n={i18n}>
      <DensityProvider>
        <MedinaPreview />
      </DensityProvider>
    </I18nProvider>,
  );
}

async function seriousViolations() {
  const results = await axe.run(document.body, {
    rules: { "color-contrast": { enabled: false } },
    resultTypes: ["violations"],
  });
  return results.violations
    .filter((violation) => violation.impact === "serious" || violation.impact === "critical")
    .map((violation) => violation.id);
}

describe("Médina visual fixture (dev only, synthetic data)", () => {
  it("renders the shell and the customer list in French without serious axe violations", async () => {
    renderPreview("fr");
    expect(screen.getByRole("heading", { level: 1, name: "Comptes clients" })).toBeTruthy();
    const table = screen.getByRole("table", { name: "Comptes clients" });
    expect(within(table).getByText("4.862.300 MAD")).toBeTruthy();
    expect(within(table).getByText("1.904.100,50 MAD")).toBeTruthy();
    expect(within(table).getAllByText("Client actif").length).toBeGreaterThan(0);
    expect(await seriousViolations()).toEqual([]);
  });

  it("renders in Arabic right-to-left with the same amount format, isolated left-to-right", async () => {
    renderPreview("ar");
    expect(document.documentElement.dir).toBe("rtl");
    expect(screen.getByRole("heading", { level: 1, name: "حسابات العملاء" })).toBeTruthy();
    const cards = screen.getByRole("list", { name: "حسابات العملاء" });
    const amount = within(cards).getByText("4.862.300 MAD");
    expect(amount.closest("bdi")?.getAttribute("dir")).toBe("ltr");
    expect(await seriousViolations()).toEqual([]);
  });
});
