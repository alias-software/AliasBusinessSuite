import type { Locator, Page } from "@playwright/test";
import { fill, isolated, type Locale, texts } from "./i18n.ts";
import { expect, type Watch } from "./test.ts";

export const atlas = { id: "019ad000-0000-7000-8000-00000000a71a", name: "Atlas Démo SARL" };
export const oasis = { id: "019ad000-0000-7000-8000-00000000045a", name: "Oasis Démo SA" };
export const mePath = "/api/v1/auth/me";
export const accountsPath = "/api/v1/crm/accounts";

export const emailOf = (user: string) => `${user}@demo.alias.example`;

export function password(): string {
  const value = process.env["ALIAS_E2E_PASSWORD"];
  if (!value) throw new Error("No password: start the tests with `pnpm e2e`.");
  return value;
}

/** The list, whatever its form: a table from 768 px, cards below. Hidden parts are not matched. */
export const accountLinks = (page: Page): Locator =>
  page.getByRole("main").locator('a[href^="/accounts/"]:not([href^="/accounts/new"])').visible();

export const accountLink = (page: Page, name: string): Locator =>
  page.getByRole("main").getByRole("link", { name, exact: true });

export const createLink = (page: Page, locale: Locale): Locator =>
  page.getByRole("main").getByRole("link", { name: texts[locale].crm.accounts.create.open });

/** The visible notification (Radix adds a second, hidden copy for screen readers for a moment). */
export const toast = (page: Page, text: string): Locator =>
  page.locator("ol > li").filter({ hasText: text });

export const companyButton = (page: Page, locale: Locale, company: string): Locator =>
  page.getByRole("button", { name: fill(texts[locale].ui.company.change, { company }) });

export function userButton(page: Page, locale: Locale, user: { name: string; role: string }) {
  const { ui } = texts[locale];
  return page.getByRole("button", {
    name: fill(ui.userMenu.labelWithDetail, { name: user.name, detail: user.role }),
  });
}

export async function switchCompany(page: Page, locale: Locale, from: string, to: string) {
  await companyButton(page, locale, from).click();
  await page.getByRole("menuitemradio", { name: to }).click();
  await expect(
    toast(page, fill(texts[locale].crm.company.switched, { company: isolated(to) })),
  ).toBeVisible();
  await expect(companyButton(page, locale, to)).toBeVisible();
}

/** The password goes in as keyboard input: the message of a failed `fill` would show it. */
export async function typePassword(page: Page, locale: Locale): Promise<void> {
  await page
    .getByLabel(texts[locale].crm.login.password, { exact: false })
    .and(page.locator("input"))
    .focus();
  await page.keyboard.insertText(password());
}

export async function signIn(page: Page, watch: Watch, locale: Locale, user: string) {
  const { login } = texts[locale].crm;
  await page.getByRole("textbox", { name: login.email }).fill(emailOf(user));
  await typePassword(page, locale);
  await page.getByRole("button", { name: login.submit }).click();
  await expect(
    page.getByRole("heading", { level: 1, name: texts[locale].crm.accounts.title }),
  ).toBeVisible();
  await watch.record();
}

/** Every account of a company, from the API with the session of the page. */
export async function accountsOf(page: Page, company: string) {
  const items: { id: string; name: string }[] = [];
  for (let number = 1; ; number++) {
    const response = await page.request.get(`${accountsPath}?page=${String(number)}&pageSize=100`, {
      headers: { "X-Alias-Company": company },
    });
    expect(response.status()).toBe(200);
    const body = (await response.json()) as { items: typeof items; totalCount: number };
    items.push(...body.items);
    if (items.length >= body.totalCount || body.items.length === 0) return items;
  }
}
