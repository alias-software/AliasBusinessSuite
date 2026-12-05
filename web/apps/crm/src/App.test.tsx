import { createI18n } from "@alias/i18n";
import { uiResources } from "@alias/ui";
import { act, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import axe from "axe-core";
import { afterEach, describe, expect, it } from "vitest";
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

afterEach(() => {
  window.localStorage.clear();
});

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

  it("switches to Arabic right-to-left with the keyboard only", async () => {
    const user = userEvent.setup();
    renderApp();
    // Tab order: skip link, wordmark, language switcher.
    await user.tab();
    expect(document.activeElement?.textContent).toBe("Aller au contenu principal");
    await user.tab();
    await user.tab();
    expect(document.activeElement).toBe(screen.getByRole("button", { name: /Changer de langue/ }));
    // QA re-review: the display preferences are the next stop, then back to the switcher.
    await user.tab();
    expect(document.activeElement).toBe(
      screen.getByRole("button", { name: "Préférences d'affichage" }),
    );
    await user.tab({ shift: true });
    expect(document.activeElement).toBe(screen.getByRole("button", { name: /Changer de langue/ }));
    await user.keyboard("{Enter}");
    // Focus starts on the first item (French); Arabic is two items down.
    await user.keyboard("{ArrowDown}{ArrowDown}{Enter}");
    await act(async () => {
      await Promise.resolve();
    });
    expect(document.documentElement.lang).toBe("ar");
    expect(document.documentElement.dir).toBe("rtl");
    expect(screen.getByRole("heading", { level: 1 }).textContent).toBe("مرحبًا بك في ALIAS CRM");
    // Focus returns to the switcher, now labelled in Arabic.
    expect(document.activeElement).toBe(screen.getByRole("button", { name: /تغيير اللغة/ }));
  });

  it("switches to the compact display from the header with the keyboard and remembers it", async () => {
    const user = userEvent.setup();
    const first = renderApp();
    const shell = screen.getByRole("banner").parentElement;
    expect(shell?.dataset["density"]).toBe("comfortable");
    // Review N-6: focus the control directly (its place in the tab order is checked in the language test).
    screen.getByRole("button", { name: "Préférences d'affichage" }).focus();
    await user.keyboard("{Enter}");
    await user.keyboard("{ArrowDown}{Enter}");
    expect(shell?.dataset["density"]).toBe("compact");
    expect(document.documentElement.dataset["density"]).toBe("compact");
    first.unmount();

    // Reloaded: the choice is kept (per browser until sign-in provides a user id).
    renderApp();
    expect(screen.getByRole("banner").parentElement?.dataset["density"]).toBe("compact");
  });

  it("names the product next to the wordmark (label in name)", () => {
    renderApp();
    const home = screen.getByRole("link", { name: "ALIAS CRM — accueil" });
    expect(home.textContent).toBe("ALIASCRM");
    expect(screen.getByRole("banner").dataset["surface"]).toBe("ink");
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
