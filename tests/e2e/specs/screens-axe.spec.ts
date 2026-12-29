import {
  accountLink,
  accountLinks,
  atlas,
  companyButton,
  createLink,
  userButton,
} from "../support/crm.ts";
import { fill, locales, switchLanguage, texts } from "../support/i18n.ts";
import { expect, expectAccessible, session, test, viewports, widths } from "../support/test.ts";

// Sign-in, list, record and create sheet are checked in the main path. Here: menus, form errors, other pages.
test.use(session("multi.company"));

for (const locale of locales) {
  for (const width of widths) {
    test.describe(`${locale} ${String(width)}`, () => {
      test.use({ viewport: viewports[width] });
      const { crm, ui, common } = texts[locale];

      test(`AT-M1-12 axe on the open menus, ${locale}, ${String(width)} px`, async ({ page }) => {
        await page.goto("/accounts");
        await switchLanguage(page, "fr", locale);
        await expect(accountLinks(page)).toHaveCount(25);
        const menus = {
          "company menu": companyButton(page, locale, atlas.name),
          "language menu": page.getByRole("button", {
            name: fill(ui.language.change, { language: common.locale[locale] }),
          }),
          "user menu": userButton(page, locale, {
            name: "Multi-sociétés Démo (synthétique)",
            role: crm.roles.SalesRep,
          }),
        };
        for (const [name, button] of Object.entries(menus)) {
          await button.click();
          const menu = page.getByRole("menu");
          await expect(menu).toBeVisible();
          await expectAccessible(page, name);
          const box = await menu.boundingBox();
          expect.soft(box?.x, `${name} inside the screen`).toBeGreaterThanOrEqual(0);
          expect
            .soft((box?.x ?? 0) + (box?.width ?? 0), `${name} inside the screen`)
            .toBeLessThanOrEqual(width);
          await page.keyboard.press("Escape");
          await expect(menu).toBeHidden();
        }
        if (width < 1024) {
          await page.getByRole("button", { name: ui.shell.openNavigation }).click();
          const menu = page.getByRole("dialog", { name: ui.shell.menu });
          await expect(menu.getByRole("link", { name: crm.nav.accounts })).toBeVisible();
          await expectAccessible(page, "navigation menu");
        }
      });

      test(`AT-M1-12 axe on form errors and an unknown page, ${locale}, ${String(width)} px`, async ({
        page,
      }) => {
        await page.goto("/accounts");
        await switchLanguage(page, "fr", locale);
        await expect(accountLinks(page)).toHaveCount(25);
        await createLink(page, locale).click();
        const form = page.getByRole("dialog", { name: crm.accounts.create.title });
        await form.getByRole("textbox", { name: crm.accounts.fields.ice }).fill("123");
        await form.getByRole("button", { name: crm.accounts.create.submit }).click();
        await expect(form.getByText(common.validation.required)).toBeVisible();
        await expect(form.getByText(common.validation.ice)).toBeVisible();
        await expectAccessible(page, "create, with errors");

        await page.goto("/nowhere");
        await switchLanguage(page, "fr", locale);
        await expect(
          page.getByRole("heading", { level: 1, name: crm.notFound.title }),
        ).toBeVisible();
        await expectAccessible(page, "unknown page");
        await page.getByRole("link", { name: crm.notFound.back }).click();
        await expect(accountLink(page, "Babouche Géante Cuir (démo)")).toBeVisible();
      });
    });
  }
}
