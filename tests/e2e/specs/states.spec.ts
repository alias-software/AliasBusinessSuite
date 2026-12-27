import type { Route } from "@playwright/test";
import { accountLinks, accountsPath, atlas, createLink } from "../support/crm.ts";
import { fill, isolated, switchLanguage, texts, type Locale } from "../support/i18n.ts";
import { expect, expectAccessible, session, test, viewports, type Width } from "../support/test.ts";

const cases: readonly (readonly [Locale, Width])[] = [
  ["fr", 1440],
  ["en", 768],
  ["ar", 390],
];
const isList = (url: URL) => url.pathname === accountsPath;

for (const [locale, width] of cases) {
  const { crm, ui } = texts[locale];
  const { accounts } = crm;
  const where = `${locale}, ${String(width)} px`;

  test.describe(where, () => {
    test.use({ viewport: viewports[width], ...session("multi.company") });

    test(`AT-M1-13 loading, ${where}`, async ({ page }) => {
      const held: Route[] = [];
      await page.route(isList, (route) => void held.push(route));
      await page.goto("/accounts");
      await switchLanguage(page, "fr", locale);
      await expect(page.getByRole("main").locator('[aria-busy="true"]')).toBeVisible();
      await expect(page.getByText(accounts.empty.title)).toBeHidden();
      await expect(accountLinks(page)).toHaveCount(0);
      await expectAccessible(page, "loading");
      expect(held).toHaveLength(1);
      await held[0]?.continue();
      await expect(accountLinks(page)).toHaveCount(25);
      await expect(page.getByRole("main").locator('[aria-busy="true"]')).toHaveCount(0);
    });

    test(`AT-M1-13 server error and retry, ${where}`, async ({ page, watch }) => {
      watch.expectFailedRequest(
        accountsPath,
        "the server responded with a status of 500 (Internal Server Error)",
      );
      await page.route(isList, (route) =>
        route.fulfill({
          status: 500,
          contentType: "application/problem+json",
          json: { type: "/problems/internal-error", status: 500, traceId: "e2e-reference" },
        }),
      );
      await page.goto("/accounts");
      await switchLanguage(page, "fr", locale);
      await expect(page.getByText(accounts.error.title)).toBeVisible();
      await expect(page.getByText(crm.problems.internalError)).toBeVisible();
      await expect(page.getByRole("main")).toContainText("e2e-reference");
      await expectAccessible(page, "error");
      await page.unroute(isList);
      await page.getByRole("button", { name: ui.actions.retry }).click();
      await expect(accountLinks(page)).toHaveCount(25);
      await expect(page.getByText(accounts.error.title)).toBeHidden();
    });

    test(`AT-M1-13 unreachable server and retry, ${where}`, async ({ page, watch }) => {
      watch.expectFailedRequest(accountsPath, "net::ERR_CONNECTION_REFUSED");
      await page.route(isList, (route) => route.abort("connectionrefused"));
      await page.goto("/accounts");
      await switchLanguage(page, "fr", locale);
      await expect(page.getByText(crm.errors.network)).toBeVisible();
      await page.unroute(isList);
      await page.getByRole("button", { name: ui.actions.retry }).click();
      await expect(accountLinks(page)).toHaveCount(25);
    });

    test(`AT-M1-13 offline banner, ${where}`, async ({ page, context }) => {
      await page.goto("/accounts");
      await switchLanguage(page, "fr", locale);
      await expect(accountLinks(page)).toHaveCount(25);
      await expect(page.getByText(ui.offline.title)).toBeHidden();
      await context.setOffline(true);
      await expect(page.getByRole("banner").getByText(ui.offline.title)).toBeVisible();
      await expect(accountLinks(page)).toHaveCount(25);
      await expectAccessible(page, "offline");
      await context.setOffline(false);
      await expect(page.getByText(ui.offline.title)).toBeHidden();
    });

    test(`AT-M1-13 search without a result, ${where}`, async ({ page }) => {
      await page.goto("/accounts?search=introuvable");
      await switchLanguage(page, "fr", locale);
      await expect(
        page.getByRole("heading", {
          name: fill(accounts.noResults.title, { search: isolated("introuvable") }),
        }),
      ).toBeVisible();
      await expectAccessible(page, "no result");
      await page.getByRole("button", { name: accounts.noResults.clear }).click();
      await expect(accountLinks(page)).toHaveCount(25);
    });

    test.describe("company without accounts", () => {
      test.use(session("e2e-empty"));

      test(`AT-M1-13 empty list, ${where}`, async ({ page }) => {
        await page.goto("/accounts");
        await switchLanguage(page, "fr", locale);
        await expect(page.getByText(accounts.empty.title)).toBeVisible();
        await expect(page.getByText(accounts.empty.text)).toBeVisible();
        await expect(accountLinks(page)).toHaveCount(0);
        await expectAccessible(page, "empty list");
        await createLink(page, locale).last().click();
        await expect(page.getByRole("dialog", { name: accounts.create.title })).toBeVisible();
      });
    });

    test.describe("read-only role", () => {
      test.use(session("read.only"));

      test(`AT-M1-13 permission denied, ${where}`, async ({ page }) => {
        const writes: string[] = [];
        page.on("request", (request) => {
          if (request.method() !== "GET") writes.push(`${request.method()} ${request.url()}`);
        });
        await page.goto("/accounts");
        await switchLanguage(page, "fr", locale);
        await expect(accountLinks(page)).toHaveCount(25);
        await expect(createLink(page, locale)).toHaveCount(0);

        await page.goto("/accounts/new");
        await switchLanguage(page, "fr", locale);
        await expect(page.getByText(ui.permissionDenied.title)).toBeVisible();
        await expect(
          page.getByText(fill(accounts.denied.create, { company: isolated(atlas.name) })),
        ).toBeVisible();
        await expect(page.getByRole("dialog")).toHaveCount(0);
        await expect(page.getByRole("textbox")).toHaveCount(0);
        await expectAccessible(page, "permission denied");
        await page.getByRole("link", { name: accounts.denied.back }).click();
        await expect(accountLinks(page)).toHaveCount(25);
        expect(writes).toEqual([]);
      });
    });
  });
}

test.describe("defect E2E-1", () => {
  test.use({ viewport: viewports[390], ...session("multi.company") });

  // Open product defect (T09c handover): the line with the number of accounts disappears during each load, and the button
  // below it jumps. A click at that moment misses it.
  test("AT-M1-13 the create button stays in place while the list loads, 390 px", async ({
    page,
  }) => {
    await page.goto("/accounts");
    await expect(accountLinks(page)).toHaveCount(25);
    const before = (await createLink(page, "fr").boundingBox())?.y;
    const held: Route[] = [];
    await page.route(isList, (route) => void held.push(route));
    await page.getByRole("searchbox", { name: texts.fr.crm.accounts.search.label }).fill("rose");
    await expect(page.getByRole("main").locator('[aria-busy="true"]')).toBeVisible();
    const during = (await createLink(page, "fr").boundingBox())?.y;
    await held[0]?.continue();
    await expect(accountLinks(page)).toHaveCount(1);
    // Only this jump is the known failure; every other result, and every error above, is a real one. Remove with the fix.
    test.fail(before === 150 && during === 128, "defect E2E-1");
    expect(during).toBe(before);
  });
});
