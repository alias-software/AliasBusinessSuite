import {
  accountLink,
  accountLinks,
  accountsPath,
  atlas,
  companyButton,
  createLink,
  mePath,
} from "../support/crm.ts";
import type { Page } from "@playwright/test";
import { switchLanguage as chooseLanguage, texts, type Locale } from "../support/i18n.ts";
import { expect, session, test, viewports, type Width } from "../support/test.ts";

// `pnpm e2e:screens`: pictures for the owner's approval, synthetic data only. Not part of the gate.
const cases: readonly (readonly [Locale, Width])[] = [
  ["fr", 1440],
  ["fr", 768],
  ["fr", 390],
  ["en", 1440],
  ["ar", 1440],
  ["ar", 390],
];

for (const [locale, width] of cases) {
  const { crm, common, ui } = texts[locale];
  const { accounts } = crm;
  const where = `${locale}-${String(width)}`;
  const shoot = async (page: Page, name: string) => {
    await page.evaluate(() => document.fonts.ready);
    await page.screenshot({
      path: `test-results/screens/${where}-${name}.png`,
      animations: "disabled",
      caret: "hide",
    });
  };

  /** Without the focus mark that the language menu leaves on its button. */
  const switchLanguage = async (page: Page, from: Locale, to: Locale) => {
    await chooseLanguage(page, from, to);
    await page.evaluate(() => {
      if (document.activeElement instanceof HTMLElement) document.activeElement.blur();
    });
  };

  test.describe(where, () => {
    // As on a phone: the scrollbar lies over the page and takes no space.
    test.use({ viewport: viewports[width], isMobile: width === 390, hasTouch: width === 390 });

    test(`sign-in ${where}`, async ({ page, watch }) => {
      watch.expectFailedRequest(mePath, "the server responded with a status of 401 ()");
      await page.goto("/");
      await switchLanguage(page, "fr", locale);
      await expect(page.getByRole("heading", { level: 1, name: crm.login.title })).toBeVisible();
      await shoot(page, "1-sign-in");
    });

    test.describe("signed in", () => {
      test.use(session("multi.company"));

      test(`accounts ${where}`, async ({ page }) => {
        await page.goto("/accounts");
        await switchLanguage(page, "fr", locale);
        await expect(accountLinks(page)).toHaveCount(25);
        await shoot(page, "2-list");
        await companyButton(page, locale, atlas.name).click();
        await expect(page.getByRole("menu")).toBeVisible();
        await shoot(page, "3-company-menu");
        await page.keyboard.press("Escape");
        await accountLink(page, "Babouche Géante Cuir (démo)").click();
        await expect(page.getByRole("dialog").getByText("ATL-020", { exact: true })).toBeVisible();
        await shoot(page, "4-record");
        await page.keyboard.press("Escape");
        await createLink(page, locale).click();
        const form = page.getByRole("dialog", { name: accounts.create.title });
        await expect(form).toBeVisible();
        await shoot(page, "5-create");
        await form.getByRole("button", { name: accounts.create.submit }).click();
        await expect(form.getByText(common.validation.required)).toBeVisible();
        await shoot(page, "6-create-error");
      });

      test(`error and offline ${where}`, async ({ page, context, watch }) => {
        watch.expectFailedRequest(accountsPath, "net::ERR_CONNECTION_REFUSED");
        await page.route(
          (url) => url.pathname === accountsPath,
          (route) => route.abort("connectionrefused"),
        );
        await page.goto("/accounts");
        await switchLanguage(page, "fr", locale);
        await expect(page.getByText(accounts.error.title)).toBeVisible();
        await context.setOffline(true);
        await expect(page.getByText(ui.offline.title)).toBeVisible();
        await shoot(page, "7-error-offline");
      });
    });

    test.describe("empty", () => {
      test.use(session("e2e-empty"));
      test(`empty ${where}`, async ({ page }) => {
        await page.goto("/accounts");
        await switchLanguage(page, "fr", locale);
        await expect(page.getByText(accounts.empty.title)).toBeVisible();
        await shoot(page, "8-empty");
      });
    });

    test.describe("read only", () => {
      test.use(session("read.only"));
      test(`denied ${where}`, async ({ page }) => {
        await page.goto("/accounts/new");
        await switchLanguage(page, "fr", locale);
        await expect(page.getByText(ui.permissionDenied.title)).toBeVisible();
        await shoot(page, "9-denied");
      });
    });
  });
}
