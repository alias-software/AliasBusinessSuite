import type { Page, Route } from "@playwright/test";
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
import { fill, isolated, texts } from "../support/i18n.ts";
import { expect, session, test, viewports, type Width } from "../support/test.ts";

const { accounts } = texts.fr.crm;
const notFound = "the server responded with a status of 404 ()";

/** The list of Oasis is complete. No count: other tests create accounts there at the same time. */
async function oasisListLoaded(page: Page): Promise<void> {
  for (const name of oasisNames) await expect(accountLink(page, name)).toBeVisible();
  await expect(page.getByRole("main").locator('[aria-busy="true"]')).toHaveCount(0);
}

interface Observer {
  /** The names shown while the header named Oasis, even for one moment. */
  leaked(): Promise<readonly string[]>;
  /** How often such names were shown under Atlas: proof that the observer sees them. */
  allowed(): number;
}

/**
 * Looks at the page after every change of it, before the browser paints, and after a reload too. Start it before a switch:
 * from the moment the header names Oasis, no account of Atlas may be in the page.
 */
async function observe(page: Page, names: readonly string[]): Promise<Observer> {
  const leaks: string[] = [];
  let company: string | null = null;
  let allowed = 0;
  await page.exposeBinding("aliasShown", (_, shown: string | null, found: string[]) => {
    // Without a header (start of the page), the last company counts.
    company = shown ?? company;
    if (company === oasis.name) leaks.push(...found);
    else if (found.length > 0) allowed++;
  });
  const start = ([companies, list]: readonly [readonly string[], readonly string[]]) => {
    const report = (
      window as unknown as Record<string, (shown: string | null, found: string[]) => void>
    )["aliasShown"];
    let last = "";
    const look = () => {
      const header = [...document.querySelectorAll("header button")]
        .map((button) => `${button.getAttribute("aria-label") ?? ""} ${button.textContent}`)
        .join(" ");
      const text = `${document.title} ${document.querySelector("body")?.textContent ?? ""}`;
      const shown = companies.find((name) => header.includes(name)) ?? null;
      const found = list.filter((name) => text.includes(name));
      const state = JSON.stringify([shown, found]);
      if (state !== last) report?.(shown, found);
      last = state;
    };
    new MutationObserver(look).observe(document, {
      childList: true,
      subtree: true,
      characterData: true,
      attributes: true,
    });
    look();
  };
  const input = [[atlas.name, oasis.name], names] as const;
  await page.addInitScript(start, input);
  await page.evaluate(start, input);
  return {
    // The reports arrive in order, so all earlier ones are here after this one.
    leaked: async () => {
      await page.evaluate(() => new Promise((done) => setTimeout(done)));
      return leaks;
    },
    allowed: () => allowed,
  };
}

/** The company of every request for accounts from now on. */
function companiesAsked(page: Page): Set<string | undefined> {
  const companies = new Set<string | undefined>();
  page.on("request", (request) => {
    if (new URL(request.url()).pathname.startsWith(accountsPath)) {
      companies.add(request.headers()["x-alias-company"]);
    }
  });
  return companies;
}

const oasisNames = ["Draa Services (démo)", "Atlas Pièces (démo)"];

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

        const observer = await observe(
          page,
          atlasAccounts.map((account) => account.name),
        );
        // Nothing of Atlas is being loaded any more: from here on every request must be for Oasis.
        const companies = companiesAsked(page);
        await switchCompany(page, "fr", atlas.name, oasis.name);
        await expect(accountLink(page, "Draa Services (démo)")).toBeVisible();
        const noResult = page.getByRole("heading", {
          name: fill(accounts.noResults.title, { search: isolated("Babouche") }),
        });
        const foreignRecord = page.getByRole("dialog", { name: accounts.detail.notFoundTitle });

        await test.step("back, through every page of the history", async () => {
          watch.expectFailedRequest(
            new URL(atlasRecord).pathname.replace("/accounts", accountsPath),
            notFound,
          );
          // list after Escape, then the record, then the search, then the first pages.
          await page.goBack();
          await expect(page).toHaveURL(/search=Babouche/);
          await expect(noResult).toBeVisible();
          await page.goBack();
          await expect(page).toHaveURL(atlasRecord);
          await expect(foreignRecord).toBeVisible();
          await page.goBack();
          await expect(foreignRecord).toBeHidden();
          await expect(page).toHaveURL(/search=Babouche/);
          await expect(noResult).toBeVisible();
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

        expect(await observer.leaked(), "accounts of Atlas shown in Oasis").toEqual([]);
        expect([...companies]).toEqual([oasis.id]);
        expect(observer.allowed(), "the observer sees the names in Atlas").toBeGreaterThan(0);
      });

      test(`AT-M1-12 AT-M1-06 during a switch, no account of the other company, ${String(width)} px`, async ({
        page,
      }) => {
        await page.goto("/accounts");
        await expect(accountLinks(page)).toHaveCount(25);
        const observer = await observe(
          page,
          (await accountsOf(page, atlas.id)).map((account) => account.name),
        );

        await test.step("with the full list of Atlas on the screen", async () => {
          const companies = companiesAsked(page);
          await switchCompany(page, "fr", atlas.name, oasis.name);
          await oasisListLoaded(page);
          expect(await observer.leaked(), "accounts of Atlas shown in Oasis").toEqual([]);
          expect([...companies]).toEqual([oasis.id]);
        });

        await test.step("while a list of Atlas is on its way", async () => {
          await switchCompany(page, "fr", oasis.name, atlas.name);
          await expect(accountLinks(page)).toHaveCount(25);
          const held: Route[] = [];
          await page.route(
            (url) => url.pathname === accountsPath,
            async (route) => {
              if (route.request().headers()["x-alias-company"] === atlas.id) held.push(route);
              else await route.continue();
            },
          );
          await page.reload();
          await expect.poll(() => held.length).toBe(1);
          const [late] = held;
          if (!late) throw new Error("No request to hold.");
          const response = await late.fetch();
          expect((await response.json()) as { totalCount: number }).toMatchObject({
            totalCount: 42,
          });
          const companies = companiesAsked(page);
          await switchCompany(page, "fr", atlas.name, oasis.name);
          await oasisListLoaded(page);
          // The answer for Atlas arrives now, after the one for Oasis.
          await late.fulfill({ response });
          await page.getByRole("searchbox", { name: accounts.search.label }).fill("Draa");
          await expect(accountLinks(page)).toHaveText(["Draa Services (démo)"]);
          await page.getByRole("searchbox", { name: accounts.search.label }).clear();
          await oasisListLoaded(page);
          expect(await observer.leaked(), "accounts of Atlas shown in Oasis").toEqual([]);
          expect([...companies]).toEqual([oasis.id]);
          expect(held).toHaveLength(1);
        });
        expect(observer.allowed(), "the observer sees the names in Atlas").toBeGreaterThan(0);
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
        const atlasAccounts = await accountsOf(await atlasUser.newPage(), atlas.id);
        await atlasUser.close();
        expect(atlasAccounts).toHaveLength(42);
        const [foreign] = atlasAccounts;
        const expectNoneOfAtlas = async () => {
          const text = await page.locator("body").innerText();
          expect(atlasAccounts.filter(({ name }) => text.includes(name))).toEqual([]);
        };
        const ids = { foreign: foreign?.id ?? "", unknown: "019ad000-0000-7000-8000-0000000000ff" };
        const shown: string[] = [];
        for (const id of [ids.foreign, ids.unknown]) {
          watch.expectFailedRequest(`${accountsPath}/${id}`, notFound);
          await page.goto(`/accounts/${id}`);
          const record = page.getByRole("dialog", { name: accounts.detail.notFoundTitle });
          await expect(record).toBeVisible();
          shown.push(await record.innerText());
          // The list behind the sheet is there too.
          await expect(
            page.locator("main").getByText("Draa Services (démo)").visible(),
          ).toBeVisible();
          await expectNoneOfAtlas();
        }
        expect(shown[0]).toBe(shown[1]);
        await page.goto("/accounts");
        await expect(accountLink(page, "Draa Services (démo)")).toBeVisible();
        await expect(page.getByText(atlas.name)).toHaveCount(0);
        await expectNoneOfAtlas();
      });
    });
  });
}
