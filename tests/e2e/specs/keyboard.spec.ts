import type { Locator, Page } from "@playwright/test";
import {
  accountLink,
  accountLinks,
  atlas,
  companyButton,
  createLink,
  emailOf,
  mePath,
  oasis,
  password,
  toast,
  userButton,
} from "../support/crm.ts";
import { fill, isolated, texts, type Locale } from "../support/i18n.ts";
import { expect, test, viewports, type Width } from "../support/test.ts";

test.use({ signsIn: true });

/** Tab until the control has the focus. It must be visible there, with a visible focus mark. */
async function tabTo(page: Page, target: Locator, key: "Tab" | "Shift+Tab" = "Tab") {
  for (let step = 0; step < 60; step++) {
    if (await target.evaluate((element) => element === document.activeElement)) {
      await expect(target).toBeInViewport();
      const marked = await target.evaluate((element) => {
        const style = getComputedStyle(element);
        return style.outlineStyle !== "none" || style.boxShadow !== "none";
      });
      expect(marked, "the focus is visible").toBe(true);
      return;
    }
    await page.keyboard.press(key);
  }
  throw new Error(`Not reached with the ${key} key: ${target.toString()}`);
}

/** Opens a menu from its focused button and chooses an entry with the arrow keys. */
async function choose(page: Page, entry: Locator) {
  await page.keyboard.press("Enter");
  await expect(entry).toBeVisible();
  for (let step = 0; step < 10; step++) {
    if (await entry.evaluate((element) => element === document.activeElement)) {
      await page.keyboard.press("Enter");
      return;
    }
    await page.keyboard.press("ArrowDown");
  }
  throw new Error(`Not reached with the arrow keys: ${entry.toString()}`);
}

// Only the keyboard: no click, no fill, no focus() in this file.
const cases: readonly (readonly [Locale, Width])[] = [
  ["fr", 1440],
  ["ar", 390],
];
for (const [locale, width] of cases) {
  test.describe(`${locale} ${String(width)}`, () => {
    test.use({ viewport: viewports[width] });

    test(`AT-M1-12 keyboard only, ${locale}, ${String(width)} px`, async ({ page, watch }) => {
      const { crm, ui, common } = texts[locale];
      const { accounts } = crm;
      const name = `Clavier Patient ${locale}-${String(width)} (démo)`;
      watch.expectFailedRequest(mePath, "the server responded with a status of 401 ()");

      await test.step("sign in", async () => {
        await page.goto("/");
        const language = page.getByRole("button", {
          name: fill(texts.fr.ui.language.change, { language: "Français" }),
        });
        await expect(language).toBeVisible();
        if (locale !== "fr") {
          await tabTo(page, language);
          await choose(page, page.getByRole("menuitemradio", { name: common.locale[locale] }));
        }
        await tabTo(page, page.getByRole("textbox", { name: crm.login.email }));
        await page.keyboard.type(emailOf(`e2e-keyboard-${locale}-${String(width)}`));
        await page.keyboard.press("Tab");
        await page.keyboard.insertText(password());
        await page.keyboard.press("Enter");
        await expect(accountLinks(page)).toHaveCount(25);
        await watch.record();
      });

      await test.step("choose the company", async () => {
        await tabTo(page, companyButton(page, locale, atlas.name));
        await choose(page, page.getByRole("menuitemradio", { name: oasis.name }));
        await expect(accountLink(page, "Draa Services (démo)")).toBeVisible();
      });

      await test.step("search and open", async () => {
        await tabTo(page, page.getByRole("searchbox", { name: accounts.search.label }));
        await page.keyboard.type("Draa");
        await expect(accountLinks(page)).toHaveCount(1);
        await tabTo(page, accountLink(page, "Draa Services (démo)"));
        await page.keyboard.press("Enter");
        const record = page.getByRole("dialog", { name: "Draa Services (démo)" });
        await expect(record).toBeVisible();
        // The focus stays in the sheet.
        for (let step = 0; step < 8; step++) {
          await page.keyboard.press("Tab");
          expect(await record.evaluate((e) => e.contains(document.activeElement))).toBe(true);
        }
        await page.keyboard.press("Escape");
        await expect(record).toBeHidden();
        await expect(accountLink(page, "Draa Services (démo)")).toBeFocused();
      });

      await test.step("create, with one mistake", async () => {
        await tabTo(page, createLink(page, locale), "Shift+Tab");
        await page.keyboard.press("Enter");
        const form = page.getByRole("dialog", { name: accounts.create.title });
        const nameField = form.getByRole("textbox", { name: accounts.fields.name });
        await expect(nameField).toBeFocused();
        await page.keyboard.press("Enter");
        await expect(nameField).toHaveAttribute("aria-invalid", "true");
        await expect(nameField).toBeFocused();
        await page.keyboard.type(name);
        await tabTo(page, form.getByRole("button", { name: accounts.create.submit }));
        await page.keyboard.press("Enter");
        await expect(form).toBeHidden();
        await expect(
          toast(page, fill(accounts.create.created, { name: isolated(name) })),
        ).toBeVisible();
      });

      await test.step("sign out", async () => {
        await tabTo(
          page,
          userButton(page, locale, {
            name: "Testeur Démo (synthétique)",
            role: crm.roles.SalesManager,
          }),
          "Shift+Tab",
        );
        await choose(page, page.getByRole("menuitem", { name: ui.userMenu.signOut }));
        await expect(page.getByRole("heading", { level: 1, name: crm.login.title })).toBeVisible();
      });
    });
  });
}
