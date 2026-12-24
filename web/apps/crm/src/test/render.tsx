import { createFakeApi, type FakeApi, type FakeUser } from "@alias/api-client/fixtures";
import { createI18n, type Locale } from "@alias/i18n";
import { uiResources } from "@alias/ui";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import axe from "axe-core";
import { expect } from "vitest";
import { App } from "../App";
import { crmResources } from "../i18n";

export interface RenderAppOptions {
  readonly fake?: FakeApi;
  /** Start URL (default `/accounts`). */
  readonly path?: string;
  readonly locale?: Locale;
  /** Starts with a server-side session for this user (as if the cookie were present). */
  readonly signedInAs?: FakeUser;
}

/**
 * Renders the whole CRM app against the in-memory fake API (synthetic data). A translation key missing in
 * every locale throws, so a test fails instead of showing a raw key.
 */
export function renderApp({
  fake = createFakeApi(),
  path = "/accounts",
  locale = "fr",
  signedInAs,
}: RenderAppOptions = {}) {
  window.history.replaceState(null, "", path);
  if (signedInAs) fake.signIn(signedInAs.email);
  const i18n = createI18n({
    locale,
    resources: [uiResources, crmResources],
    onMissingKey: (missingLocale, namespace, key) => {
      throw new Error(`Missing translation ${missingLocale}:${namespace}:${key}`);
    },
  });
  const user = userEvent.setup();
  const result = render(<App i18n={i18n} fetch={fake.fetch} />);
  return { fake, user, i18n, ...result };
}

/** Waits for the accounts list (first data row in the table). */
export async function findAccountsTable() {
  const table = await screen.findByRole("table");
  await screen.findAllByRole("link", { name: /SA|SARL|Groupe|Services|Export|Distribution/ });
  return table;
}

/** axe-core WCAG A/AA + best practice; fails on serious or critical (contrast is checked from tokens). */
export async function expectNoSeriousA11yViolations(context: Element = document.body) {
  const results = await axe.run(context, {
    runOnly: {
      type: "tag",
      values: ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa", "best-practice"],
    },
    rules: {
      "color-contrast": { enabled: false },
      // Experimental in axe-core (off by default); QA's browser run enables it (WCAG 2.5.3, review F1).
      "label-content-name-mismatch": { enabled: true },
    },
    resultTypes: ["violations"],
  });
  const serious = results.violations
    .filter((violation) => violation.impact === "serious" || violation.impact === "critical")
    .map(
      (violation) =>
        `${violation.id}: ${violation.nodes.map((node) => node.target.join(" ")).join(", ")}`,
    );
  expect(serious).toEqual([]);
}
