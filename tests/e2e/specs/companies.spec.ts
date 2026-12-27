import type { Page } from "@playwright/test";
import {
  accountLink,
  accountLinks,
  accountsOf,
  accountsPath,
  atlas,
  companyButton,
  oasis,
  switchCompany,
} from "../support/crm.ts";
import { texts } from "../support/i18n.ts";
import { expect, session, test, viewports, type Width } from "../support/test.ts";

const { accounts } = texts.fr.crm;
const notFound = "the server responded with a status of 404 ()";

/** Reports every one of these names that appears in the page, even for one moment and after a reload. */
async function watchFor(page: Page, names: readonly string[]): Promise<string[]> {
  const seen: string[] = [];
  await page.exposeBinding("aliasNameSeen", (_, name: string) => seen.push(name));
  const observe = (list: readonly string[]) => {
    const report = (window as unknown as Record<string, (name: string) => void>)["aliasNameSeen"];
    const look = () => {
      const text = `${document.title} ${document.querySelector("body")?.textContent ?? ""}`;
      for (const name of list) if (text.includes(name)) report?.(name);
    };
    new MutationObserver(look).observe(document, {
      childList: true,
      subtree: true,
      characterData: true,
    });
    look();
  };
  await page.addInitScript(observe, names);
  await page.evaluate(observe, names);
  return seen;
}

const sizes: readonly Width[] = [1440, 390];
for (const width of sizes) {
  test.describe(String(width), () => {
    test.use({ viewport: viewports[width] });

    test.describe("user of both companies", () => {
      test.use(session("multi.company"));

      test(`AT-M1-12 AT-M1-06 after a switch, no account of the other company, ${String(width)} px`, async ({
        page,
        watch,
      }) => {
        await page.goto("/accounts");
        await expect(accountLinks(page)).toHaveCount(25);
        const atlasAccounts = await accountsOf(page, atlas.id);
        expect(atlasAccounts).toHaveLength(42);
        // A record of Atlas in the history, with a search and a second page.
        await page.getByRole("button", { name: texts.fr.ui.pagination.next }).click();
        await expect(accountLinks(page)).toHaveCount(17);
        await page.getByRole("searchbox", { name: accounts.search.label }).fill("Babouche");
        const link = accountLink(page, "Babouche Géante Cuir (démo)");
        await link.click();
        await expect(
          page.getByRole("dialog", { name: "Babouche Géante Cuir (démo)" }),
        ).toBeVisible();
        const atlasRecord = page.url();
        await page.keyboard.press("Escape");
        await expect(page.getByRole("dialog")).toHaveCount(0);

        await switchCompany(page, "fr", atlas.name, oasis.name);
        await expect(accountLink(page, "Draa Services (démo)")).toBeVisible();
        const companies = new Set<string | undefined>();
        page.on("request", (request) => {
          if (new URL(request.url()).pathname.startsWith(accountsPath)) {
            companies.add(request.headers()["x-alias-company"]);
          }
        });
        const seen = await watchFor(
          page,
          atlasAccounts.map((account) => account.name),
        );
        const foreignRecord = page.getByRole("dialog", { name: accounts.detail.notFoundTitle });

        await test.step("back, through every page of the history", async () => {
          watch.expectFailedRequest(
            new URL(atlasRecord).pathname.replace("/accounts", accountsPath),
            notFound,
          );
          // list after Escape, then the record, then the search, then the first pages.
          await page.goBack();
          await expect(page).toHaveURL(/search=Babouche/);
          await page.goBack();
          await expect(page).toHaveURL(atlasRecord);
          await expect(foreignRecord).toBeVisible();
          await page.goBack();
          await expect(foreignRecord).toBeHidden();
          await page.goBack();
          await expect(page).toHaveURL("/accounts");
          await expect(accountLink(page, "Draa Services (démo)")).toBeVisible();
          await expect(companyButton(page, "fr", oasis.name)).toBeVisible();
        });

        await test.step("by address, by reload and back to a loaded page", async () => {
          await page.goto(atlasRecord);
          await expect(foreignRecord).toBeVisible();
          await page.reload();
          await expect(foreignRecord).toBeVisible();
          await page.goto("/accounts?search=ATL-0");
          await expect(accountLinks(page)).toHaveText(["Atlas Pièces (démo)"]);
          await page.goBack();
          await expect(foreignRecord).toBeVisible();
        });

        expect(seen, "accounts of Atlas shown in Oasis").toEqual([]);
        expect([...companies]).toEqual([oasis.id]);
        // The observer works: back in Atlas, the names are seen.
        await page.goto("/accounts");
        await switchCompany(page, "fr", oasis.name, atlas.name);
        await expect(accountLinks(page)).toHaveCount(25);
        expect(seen.length).toBeGreaterThan(0);
      });
    });

    test.describe("user of the other company only", () => {
      test.use(session("oasis.rep"));

      test(`AT-M1-12 AT-M1-06 the address of a foreign account looks like an unknown one, ${String(width)} px`, async ({
        page,
        browser,
        baseURL,
        watch,
      }) => {
        const atlasUser = await browser.newContext({
          ...session("read.only"),
          ...(baseURL ? { baseURL } : {}),
        });
        const [foreign] = await accountsOf(await atlasUser.newPage(), atlas.id);
        await atlasUser.close();
        const ids = { foreign: foreign?.id ?? "", unknown: "019ad000-0000-7000-8000-0000000000ff" };
        const shown: string[] = [];
        for (const id of [ids.foreign, ids.unknown]) {
          watch.expectFailedRequest(`${accountsPath}/${id}`, notFound);
          await page.goto(`/accounts/${id}`);
          const record = page.getByRole("dialog", { name: accounts.detail.notFoundTitle });
          await expect(record).toBeVisible();
          shown.push(await record.innerText());
        }
        expect(shown[0]).toBe(shown[1]);
        await page.goto("/accounts");
        await expect(accountLink(page, "Draa Services (démo)")).toBeVisible();
        await expect(page.getByText(atlas.name)).toHaveCount(0);
      });
    });
  });
}
