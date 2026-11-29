import { createI18n } from "@alias/i18n";
import { uiResources } from "@alias/ui";
import { act, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import axe from "axe-core";
import { describe, expect, it } from "vitest";
import { App } from "./App";
import { crmResources } from "./i18n";

function renderApp() {
  const i18n = createI18n({
    resources: [uiResources, crmResources],
    onMissingKey: (locale, namespace, key) => {
      throw new Error(`Missing translation ${locale}:${namespace}:${key}`);
    },
  });
  return { i18n, ...render(<App i18n={i18n} />) };
}

describe("CRM App", () => {
  it("starts in French, left-to-right, inside the ALIAS shell", () => {
    renderApp();
    expect(document.documentElement.lang).toBe("fr");
    expect(document.documentElement.dir).toBe("ltr");
    expect(
      screen.getByRole("heading", { level: 1, name: "Bienvenue dans ALIAS CRM" }),
    ).toBeTruthy();
    expect(screen.getByRole("banner")).toBeTruthy();
    expect(screen.getByRole("main")).toBeTruthy();
    expect(document.title).toBe("ALIAS CRM");
  });

  it("switches to Arabic right-to-left with the keyboard", async () => {
    const user = userEvent.setup();
    renderApp();
    screen.getByRole("button", { name: /Changer de langue/ }).focus();
    await user.keyboard("{Enter}");
    await user.click(screen.getByRole("menuitemradio", { name: "العربية" }));
    await act(async () => {
      await Promise.resolve();
    });
    expect(document.documentElement.lang).toBe("ar");
    expect(document.documentElement.dir).toBe("rtl");
    expect(screen.getByRole("heading", { level: 1 }).textContent).toBe("مرحبًا بك في ALIAS CRM");
  });

  it("has no serious or critical axe violations", async () => {
    renderApp();
    const results = await axe.run(document.body, {
      rules: { "color-contrast": { enabled: false } },
      resultTypes: ["violations"],
    });
    const serious = results.violations.filter(
      (violation) => violation.impact === "serious" || violation.impact === "critical",
    );
    expect(serious.map((violation) => violation.id)).toEqual([]);
  });
});
