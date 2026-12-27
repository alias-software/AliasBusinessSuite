import {
  accountLink,
  accountLinks,
  createLink,
  mePath,
  oasis,
  atlas,
  signIn,
  switchCompany,
  toast,
  userButton,
} from "../support/crm.ts";
import { directionOf, fill, isolated, locales, switchLanguage, texts } from "../support/i18n.ts";
import { expect, expectAccessible, test, viewports, widths } from "../support/test.ts";

test.use({ signsIn: true });

for (const locale of locales) {
  for (const width of widths) {
    test.describe(`${locale} ${String(width)}`, () => {
      test.use({ viewport: viewports[width] });

      test(`AT-M1-12 main path, ${locale}, ${String(width)} px`, async ({ page, watch }, info) => {
        const { crm, ui } = texts[locale];
        const { accounts } = crm;
        const user = `e2e-${info.project.name}-${locale}-${String(width)}`;
        const list = page.getByRole("heading", { level: 1, name: accounts.title });
        watch.expectFailedRequest(mePath, "the server responded with a status of 401 ()");

        await test.step("sign in, French first", async () => {
          await page.goto("/");
          await expect(page.getByRole("heading", { level: 1, name: "Connexion" })).toBeVisible();
          await expect(page.locator("html")).toHaveAttribute("lang", "fr");
          await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
          await switchLanguage(page, "fr", locale);
          await expect(page).toHaveTitle(crm.login.documentTitle);
          await expectAccessible(page, "sign-in");
          await signIn(page, watch, locale, user);
          await expect(page).toHaveURL("/accounts");
          await expect(page.locator("html")).toHaveAttribute("dir", directionOf(locale));
        });

        await test.step("list, then the other company", async () => {
          await expect(accountLinks(page)).toHaveCount(25);
          await expectAccessible(page, "list");
          if (width === 1440) {
            // The page is mirrored in Arabic: navigation at the right.
            const navigation = await page
              .getByRole("navigation", { name: ui.shell.navigation })
              .boundingBox();
            const main = await page.getByRole("main").boundingBox();
            expect((navigation?.x ?? 0) > (main?.x ?? 0)).toBe(locale === "ar");
          }
          await switchCompany(page, locale, atlas.name, oasis.name);
          await expect(accountLink(page, "Draa Services (démo)")).toBeVisible();
          await expect(accountLink(page, "Atlas Pièces (démo)")).toBeVisible();
        });

        await test.step("search and open a record", async () => {
          await page.getByRole("searchbox", { name: accounts.search.label }).fill("oas-001");
          await expect(page).toHaveURL("/accounts?search=oas-001");
          await expect(accountLinks(page)).toHaveCount(1);
          await accountLink(page, "Draa Services (démo)").click();
          const record = page.getByRole("dialog", { name: "Draa Services (démo)" });
          await expect(record.getByText("OAS-001", { exact: true })).toBeVisible();
          await expect(record.getByText("000000000000004", { exact: true })).toBeVisible();
          await expect(record.getByText(accounts.source.manual)).toBeVisible();
          await expectAccessible(page, "record");
          if (width !== 390) {
            // The sheet comes from the end side: right, or left in Arabic.
            const box = await record.boundingBox();
            const middle = (box?.x ?? 0) + (box?.width ?? 0) / 2;
            expect(middle < width / 2).toBe(locale === "ar");
          }
          await record.getByRole("button", { name: ui.drawer.close }).click();
          await expect(record).toBeHidden();
          // WebKit does not focus a link on a click, so nothing can get the focus back there.
          if (info.project.name !== "webkit") {
            await expect(accountLink(page, "Draa Services (démo)")).toBeFocused();
          }
        });

        // Created in Oasis only: other tests count on the seeded accounts of Atlas.
        const key = `${info.project.name}-${locale}-${String(width)}-${String(info.repeatEachIndex)}`;
        const name =
          locale === "ar" ? `سحابة خيالية ${key} (تجريبي)` : `Cigale Numérique ${key} (démo)`;
        await test.step("create", async () => {
          await page.getByRole("searchbox", { name: accounts.search.label }).clear();
          await expect(page).toHaveURL("/accounts");
          // Not before the list is complete: until then the button moves (defect E2E-1, states.spec.ts).
          await expect(accountLink(page, "Atlas Pièces (démo)")).toBeVisible();
          await createLink(page, locale).click();
          const form = page.getByRole("dialog", { name: accounts.create.title });
          await expect(form.getByRole("textbox", { name: accounts.fields.name })).toBeFocused();
          await expectAccessible(page, "create");
          await form.getByRole("textbox", { name: accounts.fields.name }).fill(name);
          await form.getByRole("textbox", { name: accounts.fields.code }).fill(`E2E-${key}`);
          await form.getByRole("textbox", { name: accounts.fields.city }).fill("Ifrane");
          await form.getByRole("button", { name: accounts.create.submit }).click();
          await expect(form).toBeHidden();
          await expect(
            toast(page, fill(accounts.create.created, { name: isolated(name) })),
          ).toBeVisible();
          await expect(accountLinks(page).first()).toHaveText(name);
          await expect(
            page.getByText(accounts.justCreated, { exact: true }).visible(),
          ).toBeVisible();
        });

        await test.step("find the new account on the server and open it", async () => {
          await page.getByRole("searchbox", { name: accounts.search.label }).fill(key);
          await expect(accountLinks(page)).toHaveText([name]);
          await accountLink(page, name).click();
          const record = page.getByRole("dialog", { name });
          await expect(record.getByText("Ifrane", { exact: true })).toBeVisible();
          await page.keyboard.press("Escape");
          await expect(record).toBeHidden();
        });

        await test.step("sign out", async () => {
          await userButton(page, locale, {
            name: "Testeur Démo (synthétique)",
            role: crm.roles.SalesManager,
          }).click();
          await page.getByRole("menuitem", { name: ui.userMenu.signOut }).click();
          const login = page.getByRole("heading", { level: 1, name: crm.login.title });
          await expect(login).toBeVisible();
          expect((await page.request.get(mePath)).status()).toBe(401);
          await page.goBack();
          await expect(login).toBeVisible();
          await expect(list).toBeHidden();
          await expect(accountLinks(page)).toHaveCount(0);
        });
      });
    });
  }
}

test("AT-M1-12 a wrong password gets the general message, and no access", async ({
  page,
  watch,
}) => {
  const { login } = texts.fr.crm;
  watch.expectFailedRequest(mePath, "the server responded with a status of 401 ()");
  watch.expectFailedRequest("/api/v1/auth/login", "the server responded with a status of 401 ()");
  await page.goto("/accounts");
  await page.getByRole("textbox", { name: login.email }).fill("nobody@demo.alias.example");
  await page.getByLabel(login.password).and(page.locator("input")).fill("not the password");
  await page.getByRole("button", { name: login.submit }).click();
  await expect(page.getByRole("alert")).toHaveText(login.errors.invalidCredentials);
  await expectAccessible(page, "refused sign-in");
  await expect(accountLinks(page)).toHaveCount(0);
});
