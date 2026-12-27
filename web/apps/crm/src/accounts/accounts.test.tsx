// T08: accounts list, search, paging, create drawer (M1 §3 rules, server error mapping, idempotency), record
// drawer, company switch and every AT-M1-13 state, against the fake API with synthetic data.
import {
  createFakeApi,
  demoCompanies,
  demoData,
  demoUsers,
  type FakeAccount,
} from "@alias/api-client/fixtures";
import { isolateText } from "@alias/i18n";
import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { expectNoSeriousA11yViolations, findAccountsTable, renderApp } from "../test/render";

const atlas = demoCompanies.atlas.id;

function only<T>(item: T | undefined): T {
  if (item === undefined) throw new Error("expected an element");
  return item;
}

function rowNames(table: HTMLElement) {
  return within(table)
    .getAllByRole("row")
    .slice(1)
    .map((row) => within(row).queryAllByRole("link")[0]?.textContent);
}

async function openCreate(user: ReturnType<typeof renderApp>["user"]) {
  await user.click(only(screen.getAllByRole("link", { name: "Nouveau compte" })[0]));
  return screen.findByRole("dialog", { name: "Nouveau compte client" });
}

afterEach(() => {
  vi.restoreAllMocks();
});

describe("accounts list", () => {
  it("AT-M1-13 loading: shows a loading skeleton, then the active company's accounts with the count", async () => {
    const fake = createFakeApi();
    const held = fake.hold({ path: "/crm/accounts" });
    renderApp({ fake, signedInAs: demoUsers.rep });
    await screen.findByRole("heading", { level: 1, name: "Comptes clients" });
    await waitFor(() => {
      expect(document.querySelector("[aria-busy='true']")).not.toBeNull();
    });
    expect(screen.getByText("Chargement des données…")).toBeTruthy();
    act(() => {
      held.release();
    });
    const table = await findAccountsTable();
    expect(rowNames(table)).toHaveLength(25);
    expect(rowNames(table)[0]).toBe("Anfa Conseil SARL");
    expect(screen.getByText("28 comptes clients")).toBeTruthy();
    expect(rowNames(table)).not.toContain("Draa Services SARL");
    const request = fake.requests.find((item) => item.path === "/crm/accounts");
    expect(request?.headers.get("X-Alias-Company")).toBe(atlas);
    expect(request?.query.get("pageSize")).toBe("25");
    expect(document.title).toBe("Comptes clients | ALIAS CRM");
  });

  it("searches by name or code (Enter) and keeps the search in the URL", async () => {
    const { user, fake } = renderApp({ signedInAs: demoUsers.rep });
    await findAccountsTable();
    const search = screen.getByRole("searchbox", { name: "Rechercher un compte" });
    await user.click(search);
    await user.paste("nor-0007");
    await user.keyboard("{Enter}");
    await waitFor(() => {
      expect(rowNames(screen.getByRole("table"))).toEqual(["Noria Logistique Nord SARL"]);
    });
    expect(window.location.search).toBe("?search=nor-0007");
    expect(fake.requests.at(-1)?.query.get("search")).toBe("nor-0007");
  });

  it("searches after a short pause while typing", async () => {
    const { user } = renderApp({ signedInAs: demoUsers.rep });
    await findAccountsTable();
    await user.click(screen.getByRole("searchbox", { name: "Rechercher un compte" }));
    await user.paste("sahara");
    await waitFor(() => {
      expect(window.location.search).toBe("?search=sahara");
    });
    await waitFor(() => {
      expect(rowNames(screen.getByRole("table"))).toEqual(["Sahara Emballages SA"]);
    });
  });

  it("AT-M1-13 empty (search): shows the empty-search state with a way to clear the search", async () => {
    const { user } = renderApp({ signedInAs: demoUsers.rep, path: "/accounts?search=zzz" });
    expect(
      await screen.findByRole("heading", {
        name: `Aucun compte ne correspond à « ${isolateText("zzz")} »`,
      }),
    ).toBeTruthy();
    await user.click(screen.getByRole("button", { name: "Effacer la recherche" }));
    await findAccountsTable();
    expect(window.location.search).toBe("");
    expect(screen.getByRole<HTMLInputElement>("searchbox").value).toBe("");
  });

  it("explains a search with a refused character, and searches again once it is corrected", async () => {
    const { user } = renderApp({
      signedInAs: demoUsers.rep,
      path: `/accounts?search=${encodeURIComponent("Sahara\u202E")}`,
    });
    const alert = await screen.findByRole("alert");
    // The search is named, not only "this value" (review CR-5); the same search is not offered again.
    expect(within(alert).getByText("Cette recherche n'est pas acceptée")).toBeTruthy();
    expect(within(alert).getByText(/caractère non autorisé, parfois invisible/)).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Réessayer" })).toBeNull();
    const search = screen.getByRole("searchbox", { name: "Rechercher un compte" });
    expect(search.getAttribute("aria-invalid")).toBe("true");
    const described = document.getElementById(search.getAttribute("aria-describedby") ?? "");
    expect(described?.contains(alert)).toBe(true);
    fireEvent.change(search, { target: { value: "Sahara" } });
    expect(search.hasAttribute("aria-invalid")).toBe(false);
    await user.click(search);
    await user.keyboard("{Enter}");
    await waitFor(() => {
      expect(rowNames(screen.getByRole("table"))).toEqual(["Sahara Emballages SA"]);
    });
  });

  it("says at the field that a search is too long, and sends no request", async () => {
    const { user, fake } = renderApp({ signedInAs: demoUsers.rep });
    await findAccountsTable();
    const lists = () => fake.requests.filter((item) => item.path === "/crm/accounts").length;
    const before = lists();
    const search = screen.getByRole("searchbox", { name: "Rechercher un compte" });
    await user.click(search);
    fireEvent.change(search, { target: { value: "x".repeat(101) } });
    const message = await screen.findByText("Saisissez au plus 100 caractères.");
    expect(search.getAttribute("aria-invalid")).toBe("true");
    const described = document.getElementById(search.getAttribute("aria-describedby") ?? "");
    expect(described?.contains(message)).toBe(true);
    await user.keyboard("{Enter}");
    // Longer than the pause after typing (300 ms).
    await act(() => new Promise((resolve) => setTimeout(resolve, 500)));
    expect(lists()).toBe(before);
    expect(window.location.search).toBe("");
    expect(rowNames(screen.getByRole("table"))).toHaveLength(25);

    fireEvent.change(search, { target: { value: "sahara" } });
    expect(screen.queryByText("Saisissez au plus 100 caractères.")).toBeNull();
    await waitFor(() => {
      expect(rowNames(screen.getByRole("table"))).toEqual(["Sahara Emballages SA"]);
    });
  });

  it("does not send a search from the address that is too long; clearing it cleans the address", async () => {
    const { fake } = renderApp({
      signedInAs: demoUsers.rep,
      path: `/accounts?search=${"x".repeat(101)}`,
    });
    await findAccountsTable();
    expect(screen.getByText("Saisissez au plus 100 caractères.")).toBeTruthy();
    expect(screen.queryByText("Cette recherche n'est pas acceptée")).toBeNull();
    expect(fake.requests.every((item) => (item.query.get("search") ?? "").length <= 100)).toBe(
      true,
    );
    fireEvent.change(screen.getByRole("searchbox"), { target: { value: "" } });
    await waitFor(() => {
      expect(window.location.search).toBe("");
    });
  });

  it("pages through the list (page size 25, at most 100)", async () => {
    const { user, fake } = renderApp({ signedInAs: demoUsers.rep });
    await findAccountsTable();
    expect(screen.getByText(/Page 1 sur 2/)).toBeTruthy();
    expect(screen.getByText(/1–25 sur 28/)).toBeTruthy();
    const next = screen.getByRole("button", { name: /Page suivante/ });
    await user.click(next);
    await waitFor(() => {
      expect(rowNames(screen.getByRole("table"))).toHaveLength(3);
    });
    expect(window.location.search).toBe("?page=2");
    expect(fake.requests.at(-1)?.query.get("page")).toBe("2");
    expect(
      fake.requests
        .filter((item) => item.path === "/crm/accounts")
        .every((item) => Number(item.query.get("pageSize")) <= 100),
    ).toBe(true);
  });

  it.each([
    ["fr", "Comptes clients", /Page suivante/, "Page 2 sur 2 (26–28 sur 28)"],
    ["ar", "حسابات العملاء", /الصفحة التالية/, "الصفحة 2 من 2 (26–28 من 28)"],
  ] as const)(
    "keeps the focus in the list at a page change, and announces the page once (%s, T09d F-1)",
    async (locale, label, next, message) => {
      const { user, fake } = renderApp({ signedInAs: demoUsers.rep, locale });
      await findAccountsTable();
      const spoken: string[] = [];
      const region = document.querySelector("[data-alias-announcer]");
      const observer = new MutationObserver(() => {
        if (region?.textContent) spoken.push(region.textContent);
      });
      if (region) observer.observe(region, { childList: true, characterData: true, subtree: true });

      const held = fake.hold({ path: "/crm/accounts" });
      screen.getByRole("button", { name: next }).focus();
      await user.keyboard("{Enter}");
      const list = screen.getByRole("group", { name: label });
      expect(document.activeElement).toBe(list);
      await waitFor(() => {
        expect(screen.queryByRole("button", { name: next })).toBeNull();
      });
      expect(document.activeElement).toBe(list);
      held.release();
      await waitFor(() => {
        expect(rowNames(screen.getByRole("table"))).toHaveLength(3);
      });
      expect(document.activeElement).toBe(list);
      await waitFor(() => {
        expect(spoken).toContain(message);
      });
      await act(() => new Promise((resolve) => setTimeout(resolve, 150)));
      observer.disconnect();
      expect(spoken.filter((text) => text === message)).toHaveLength(1);
      expect(
        screen.getByRole("navigation", { name: /Pagination|ترقيم/ }).querySelector("[aria-live]"),
      ).toBeNull();

      await user.tab();
      // jsdom has no layout: the table counts as scrolling, so its scroller is a stop of its own first.
      if (document.activeElement?.getAttribute("role") === "region") await user.tab();
      expect(document.activeElement).toBe(
        within(screen.getByRole("table")).getAllByRole("link")[0],
      );
    },
  );

  it("keeps the focus in the list when the next page fails, and when it is retried (T09d F-1)", async () => {
    const { user, fake } = renderApp({ signedInAs: demoUsers.rep });
    await findAccountsTable();
    fake.failNext({ path: "/crm/accounts" }, { status: 500, problem: { status: 500 } });
    await user.click(screen.getByRole("button", { name: /Page suivante/ }));
    await screen.findByRole("alert");
    const list = screen.getByRole("group", { name: "Comptes clients" });
    expect(document.activeElement).toBe(list);
    await user.tab();
    expect(document.activeElement).toBe(screen.getByRole("button", { name: "Réessayer" }));
    await user.keyboard("{Enter}");
    expect(document.activeElement).toBe(list);
    await waitFor(() => {
      expect(rowNames(screen.getByRole("table"))).toHaveLength(3);
    });
    expect(document.activeElement).toBe(list);
    await waitFor(() => {
      expect(document.querySelector("[data-alias-announcer]")?.textContent).toBe(
        "Page 2 sur 2 (26–28 sur 28)",
      );
    });
  });

  it.each([
    ["fr", "Rechercher un compte", "Effacer la recherche"],
    ["ar", "البحث عن حساب", "مسح البحث"],
  ] as const)(
    "puts the focus in the search field after clearing it (%s, T09d)",
    async (locale, field, clear) => {
      const { user } = renderApp({
        signedInAs: demoUsers.rep,
        locale,
        path: "/accounts?search=zzz",
      });
      (await screen.findByRole("button", { name: clear })).focus();
      await user.keyboard("{Enter}");
      const search = screen.getByRole<HTMLInputElement>("searchbox", { name: field });
      expect(document.activeElement).toBe(search);
      await findAccountsTable();
      expect(document.activeElement).toBe(search);
      expect(search.value).toBe("");
    },
  );

  it("puts the focus in the page when a sheet closes and its opener is gone (T09d)", async () => {
    const fake = createFakeApi({ ...demoData(), accounts: [] });
    const { user } = renderApp({ fake, signedInAs: demoUsers.rep });
    await screen.findByRole("heading", { name: "Aucun compte client pour le moment" });
    // The button of the empty list, which goes when the first account is there.
    await user.click(only(screen.getAllByRole("link", { name: "Nouveau compte" }).at(-1)));
    await screen.findByRole("dialog", { name: "Nouveau compte client" });
    await user.paste("Premier SARL");
    await user.click(screen.getByRole("button", { name: "Créer le compte" }));
    await waitFor(() => {
      expect(screen.queryByRole("dialog")).toBeNull();
    });
    await waitFor(() => {
      expect(document.activeElement).toBe(screen.getByRole("main"));
    });
  });

  it("keeps the focus in the record's sheet when its load is retried (T09d)", async () => {
    const fake = createFakeApi();
    fake.failNext({ path: /^\/crm\/accounts\/.+/ }, { status: 500, problem: { status: 500 } });
    const { user } = renderApp({
      fake,
      signedInAs: demoUsers.rep,
      path: "/accounts/0190f3a1-0000-7000-8000-000000000001",
    });
    await user.click(await screen.findByRole("button", { name: "Réessayer" }));
    const sheet = await screen.findByRole("dialog", { name: "Sahara Emballages SA" });
    await waitFor(() => {
      expect(sheet.contains(document.activeElement)).toBe(true);
    });
  });

  it("puts the focus in the page after the way back from a refused create (T09d)", async () => {
    const { user } = renderApp({ signedInAs: demoUsers.readOnly, path: "/accounts/new" });
    await user.click(await screen.findByRole("link", { name: "Retour aux comptes clients" }));
    await findAccountsTable();
    expect(document.activeElement).toBe(screen.getByRole("main"));
  });

  it("gives a list seen before its own height back while it loads, for the position after Back (T09d F-2)", async () => {
    const height = vi.spyOn(HTMLElement.prototype, "offsetHeight", "get").mockReturnValue(1500);
    const { user, fake } = renderApp({ signedInAs: demoUsers.rep });
    await findAccountsTable();
    height.mockReturnValue(200);
    await user.click(screen.getByRole("button", { name: /Page suivante/ }));
    await waitFor(() => {
      expect(rowNames(screen.getByRole("table"))).toHaveLength(3);
    });
    const held = fake.hold({ path: "/crm/accounts" });
    await user.click(screen.getByRole("button", { name: /Page précédente/ }));
    expect(screen.getByRole("group", { name: "Comptes clients" }).style.minHeight).toBe("1500px");
    held.release();
    await waitFor(() => {
      expect(rowNames(screen.getByRole("table"))).toHaveLength(25);
    });
    height.mockRestore();
  });

  it("changes the address before it scrolls to the top, so Back finds the old position (T09d F-2)", async () => {
    const { user } = renderApp({ signedInAs: demoUsers.rep });
    await findAccountsTable();
    const steps: string[] = [];
    const push = vi.spyOn(window.history, "pushState").mockImplementation(() => {
      steps.push("address");
    });
    const scroll = vi
      .spyOn(document.documentElement, "scrollTop", "set")
      .mockImplementation((top) => {
        steps.push(`scroll ${String(top)}`);
      });
    await user.click(screen.getByRole("button", { name: /Page suivante/ }));
    expect(steps).toEqual(["address", "scroll 0"]);
    push.mockRestore();
    scroll.mockRestore();
  });

  it("replaces a page past the end with the last page (review L3)", async () => {
    renderApp({ signedInAs: demoUsers.rep, path: "/accounts?page=9" });
    await waitFor(() => {
      expect(window.location.search).toBe("?page=2");
    });
    await waitFor(() => {
      expect(rowNames(screen.getByRole("table"))).toHaveLength(3);
    });
    expect(screen.queryByText("Aucun compte client pour le moment")).toBeNull();
  });

  it.each(["1e1", "+2", "2.5", "-1", "0", "abc", "2147483648", "99999999999999999999"])(
    "reads a malformed page number %s as page 1 (review nit)",
    async (value) => {
      const { fake } = renderApp({ signedInAs: demoUsers.rep, path: `/accounts?page=${value}` });
      await findAccountsTable();
      const list = fake.requests.filter((request) => request.path === "/crm/accounts");
      expect(list.at(-1)?.query.get("page")).toBe("1");
    },
  );

  it("AT-M1-13 empty: shows the empty state with the create action for a role that may create", async () => {
    const fake = createFakeApi({ ...demoData(), accounts: [] });
    renderApp({ fake, signedInAs: demoUsers.rep });
    expect(
      await screen.findByRole("heading", { name: "Aucun compte client pour le moment" }),
    ).toBeTruthy();
    expect(screen.getAllByRole("link", { name: "Nouveau compte" }).length).toBeGreaterThan(0);
    // Only what the user can do here: M1 has no screen for the ERP sync (E2E-2).
    expect(screen.getByText("Créez le premier compte client de cette société.")).toBeTruthy();
  });

  it("keeps the height of the list while it loads again: the scrollbar stays, nothing moves sideways", async () => {
    vi.spyOn(HTMLElement.prototype, "offsetHeight", "get").mockReturnValue(1500);
    const fake = createFakeApi();
    const first = fake.hold({ path: "/crm/accounts" });
    renderApp({ fake, signedInAs: demoUsers.rep });
    const list = () => screen.getByRole("table").closest<HTMLElement>("[style]")?.style.minHeight;
    await screen.findByRole("table");
    expect(list()).toBe("100dvh");
    first.release();
    await findAccountsTable();
    expect(list() ?? "").toBe("");
    const second = fake.hold({ path: "/crm/accounts" });
    fireEvent.change(screen.getByRole("searchbox"), { target: { value: "sahara" } });
    await waitFor(() => {
      expect(list()).toBe("1500px");
    });
    second.release();
    await waitFor(() => {
      expect(rowNames(screen.getByRole("table"))).toEqual(["Sahara Emballages SA"]);
    });
    expect(list() ?? "").toBe("");
    vi.restoreAllMocks();
  });

  it("AT-M1-13 empty: a role that may not create is not asked to", async () => {
    const fake = createFakeApi({ ...demoData(), accounts: [] });
    renderApp({ fake, signedInAs: demoUsers.readOnly });
    await screen.findByRole("heading", { name: "Aucun compte client pour le moment" });
    expect(
      screen.getByText("Les comptes de cette société apparaîtront ici dès qu'ils seront créés."),
    ).toBeTruthy();
    expect(screen.queryByText(/Créez/)).toBeNull();
    expect(screen.queryByRole("link", { name: "Nouveau compte" })).toBeNull();
  });

  it("keeps the place of the count while it is unknown, silent for screen readers (E2E-1)", async () => {
    const fake = createFakeApi();
    const held = fake.hold({ path: "/crm/accounts" });
    renderApp({ fake, signedInAs: demoUsers.rep });
    const title = await screen.findByRole("heading", { level: 1, name: "Comptes clients" });
    const line = title.nextElementSibling;
    expect(line?.tagName).toBe("P");
    expect(line?.textContent).toBe("\u00a0");
    expect(line?.getAttribute("aria-hidden")).toBe("true");
    held.release();
    const count = await screen.findByText("28 comptes clients");
    expect(count.previousElementSibling).toBe(title);
    expect(count.hasAttribute("aria-hidden")).toBe(false);
    expect(title.parentElement?.querySelectorAll("p")).toHaveLength(1);

    // The next load: the last count keeps its place, hidden from everyone.
    const again = fake.hold({ path: "/crm/accounts" });
    fireEvent.change(screen.getByRole("searchbox"), { target: { value: "sahara" } });
    await waitFor(() => {
      expect(title.nextElementSibling?.getAttribute("aria-hidden")).toBe("true");
    });
    expect(title.nextElementSibling?.className).toContain("invisible");
    expect(title.nextElementSibling?.textContent).toBe("28 comptes clients");
    again.release();
    expect((await screen.findByText("1 compte client")).hasAttribute("aria-hidden")).toBe(false);
  });

  it("AT-M1-13 error: shows an error with a support reference and retries", async () => {
    const fake = createFakeApi();
    fake.failNext(
      { path: "/crm/accounts" },
      { status: 500, problem: { status: 500, traceId: "00-trace-42" } },
    );
    const { user } = renderApp({ fake, signedInAs: demoUsers.rep });
    const alert = await screen.findByRole("alert");
    expect(within(alert).getByText("Impossible d'afficher les comptes clients")).toBeTruthy();
    expect(within(alert).getByText(/00-trace-42/)).toBeTruthy();
    await user.click(within(alert).getByRole("button", { name: "Réessayer" }));
    await findAccountsTable();
  });

  it("AT-M1-13 error: explains a known problem type (company-header-invalid) by its slug", async () => {
    const fake = createFakeApi();
    fake.failNext(
      { path: "/crm/accounts" },
      {
        status: 400,
        problem: {
          type: "/problems/company-header-invalid",
          messageKey: "company.header_invalid",
          title: "Invalid company header.",
          traceId: "00-trace-43",
        },
      },
    );
    renderApp({ fake, signedInAs: demoUsers.rep });
    const alert = await screen.findByRole("alert");
    expect(within(alert).getByText(/La société active n'a pas été reconnue/)).toBeTruthy();
    expect(within(alert).queryByText(/Invalid company header|company\.header_invalid/)).toBeNull();
  });

  it("AT-M1-13 error (network): says when the server cannot be reached", async () => {
    const fake = createFakeApi();
    fake.failNext({ path: "/crm/accounts" }, "network");
    renderApp({ fake, signedInAs: demoUsers.rep });
    expect(await screen.findByText(/Le serveur est injoignable/)).toBeTruthy();
  });

  it("AT-M1-13 permission denied: shows permission denied when the API answers 403", async () => {
    const fake = createFakeApi();
    fake.failNext({ path: "/crm/accounts" }, { status: 403, problem: { status: 403 } });
    renderApp({ fake, signedInAs: demoUsers.rep });
    expect(await screen.findByRole("heading", { name: "Accès non autorisé" })).toBeTruthy();
  });

  it("AT-M1-13 offline: shows the offline banner when the connection drops", async () => {
    renderApp({ signedInAs: demoUsers.rep });
    await findAccountsTable();
    vi.spyOn(navigator, "onLine", "get").mockReturnValue(false);
    act(() => {
      window.dispatchEvent(new Event("offline"));
    });
    expect(screen.getByText("Vous êtes hors ligne.")).toBeTruthy();
  });

  it("has no serious axe violation on the list, in French and in Arabic", async () => {
    const { unmount } = renderApp({ signedInAs: demoUsers.rep });
    await findAccountsTable();
    await expectNoSeriousA11yViolations();
    unmount();
    renderApp({ signedInAs: demoUsers.rep, locale: "ar" });
    await findAccountsTable();
    expect(document.documentElement.dir).toBe("rtl");
    expect(screen.getByRole("heading", { level: 1, name: "حسابات العملاء" })).toBeTruthy();
    await expectNoSeriousA11yViolations();
  });
});

describe("permissions (AT-M1-07, AT-M1-13)", () => {
  it("offers no create action to ReadOnly", async () => {
    renderApp({ signedInAs: demoUsers.readOnly });
    await findAccountsTable();
    expect(screen.queryByRole("link", { name: "Nouveau compte" })).toBeNull();
  });

  it("shows permission denied on the direct create route for ReadOnly, without calling the API", async () => {
    const { fake } = renderApp({ signedInAs: demoUsers.readOnly, path: "/accounts/new" });
    expect(await screen.findByRole("heading", { name: "Accès non autorisé" })).toBeTruthy();
    expect(
      screen.getByText(
        `Votre rôle chez ${isolateText("Atlas Démo SARL")} ne permet pas de créer des comptes clients.`,
      ),
    ).toBeTruthy();
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(fake.requests.some((item) => item.method === "POST")).toBe(false);
    expect(screen.getByRole("link", { name: "Retour aux comptes clients" })).toBeTruthy();
  });

  it("denies the list to a role without crm.accounts.read", async () => {
    const fake = createFakeApi();
    fake.setRoles(demoUsers.rep.id, atlas, ["Auditor"]);
    renderApp({ fake, signedInAs: demoUsers.rep });
    expect(
      await screen.findByText(
        `Votre rôle chez ${isolateText("Atlas Démo SARL")} ne permet pas de consulter les comptes clients.`,
      ),
    ).toBeTruthy();
    expect(fake.requests.some((item) => item.path === "/crm/accounts")).toBe(false);
  });
});

describe("create drawer (M1 §3)", () => {
  it("opens on the name field with MA preselected, and closes back to the list (Escape)", async () => {
    const { user } = renderApp({ signedInAs: demoUsers.rep });
    await findAccountsTable();
    const dialog = await openCreate(user);
    expect(window.location.pathname).toBe("/accounts/new");
    expect(document.activeElement).toBe(within(dialog).getByLabelText(/Raison sociale/));
    expect(within(dialog).getByLabelText<HTMLSelectElement>(/Pays/).value).toBe("MA");
    expect(within(dialog).getByRole("option", { name: "Maroc" })).toBeTruthy();
    await expectNoSeriousA11yViolations(dialog);
    await user.keyboard("{Escape}");
    await waitFor(() => {
      expect(screen.queryByRole("dialog")).toBeNull();
    });
    expect(window.location.pathname).toBe("/accounts");
  });

  it.each([
    ["Escape", "{Escape}"],
    ["Annuler", null],
  ])(
    "returns focus to the 'Nouveau compte' link after closing with %s (review F-R2-1)",
    async (_label, key) => {
      const { user } = renderApp({ signedInAs: demoUsers.rep });
      await findAccountsTable();
      const link = only(screen.getAllByRole("link", { name: "Nouveau compte" })[0]);
      link.focus();
      await user.keyboard("{Enter}");
      const dialog = await screen.findByRole("dialog", { name: "Nouveau compte client" });
      await waitFor(() => {
        expect(document.activeElement).toBe(within(dialog).getByLabelText(/Raison sociale/));
      });
      if (key) await user.keyboard(key);
      else await user.click(within(dialog).getByRole("button", { name: "Annuler" }));
      await waitFor(() => {
        expect(screen.queryByRole("dialog")).toBeNull();
      });
      await waitFor(() => {
        expect(document.activeElement).toBe(link);
      });
    },
  );

  it("returns focus to the 'Nouveau compte' link after a successful create (review F-R2-1)", async () => {
    const { user } = renderApp({ signedInAs: demoUsers.rep });
    await findAccountsTable();
    const link = only(screen.getAllByRole("link", { name: "Nouveau compte" })[0]);
    link.focus();
    await user.keyboard("{Enter}");
    await screen.findByRole("dialog", { name: "Nouveau compte client" });
    await user.paste("Focus Retour SARL");
    await user.click(screen.getByRole("button", { name: "Créer le compte" }));
    expect(
      await screen.findByText(`Compte « ${isolateText("Focus Retour SARL")} » créé`),
    ).toBeTruthy();
    await waitFor(() => {
      expect(screen.queryByRole("dialog")).toBeNull();
    });
    await waitFor(() => {
      expect(document.activeElement).toBe(link);
    });
  });

  it("keeps a new create sheet open when an earlier, closed create completes (review N3)", async () => {
    const fake = createFakeApi();
    const held = fake.hold({ method: "POST", path: "/crm/accounts" });
    const { user } = renderApp({ fake, signedInAs: demoUsers.rep, path: "/accounts/new" });
    await screen.findByRole("dialog", { name: "Nouveau compte client" });
    await user.paste("Premier Client SARL");
    await user.click(screen.getByRole("button", { name: "Créer le compte" }));
    await user.keyboard("{Escape}");
    await waitFor(() => {
      expect(screen.queryByRole("dialog")).toBeNull();
    });
    await user.click(only(screen.getAllByRole("link", { name: "Nouveau compte" })[0]));
    const second = await screen.findByRole("dialog", { name: "Nouveau compte client" });
    await user.paste("Second Client SARL");
    act(() => {
      held.release();
    });
    expect(
      await screen.findByText(`Compte « ${isolateText("Premier Client SARL")} » créé`),
    ).toBeTruthy();
    expect(window.location.pathname).toBe("/accounts/new");
    expect(screen.getByRole("dialog", { name: "Nouveau compte client" })).toBe(second);
    expect(within(second).getByLabelText<HTMLInputElement>(/Raison sociale/).value).toBe(
      "Second Client SARL",
    );
  });

  it("checks every §3 rule before sending and focuses the first invalid field", async () => {
    const { user, fake } = renderApp({ signedInAs: demoUsers.rep, path: "/accounts/new" });
    const dialog = await screen.findByRole("dialog", { name: "Nouveau compte client" });
    const field = (label: RegExp) => within(dialog).getByLabelText<HTMLInputElement>(label);
    fireEvent.change(field(/Raison sociale/), { target: { value: "A" } });
    fireEvent.change(field(/Code client/), { target: { value: "C".repeat(31) } });
    fireEvent.change(field(/^ICE/), { target: { value: "12345678901234" } });
    fireEvent.change(field(/E-mail/), { target: { value: "contact@exemple" } });
    fireEvent.change(field(/Téléphone/), { target: { value: "1".repeat(31) } });
    fireEvent.change(field(/Ville/), { target: { value: "v".repeat(101) } });
    await user.click(screen.getByRole("button", { name: "Créer le compte" }));

    expect(within(dialog).getByRole("alert").textContent).toBe("Corrigez les 6 champs signalés.");
    expect(document.activeElement).toBe(field(/Raison sociale/));
    const errorOf = (label: RegExp) => {
      const input = field(label);
      expect(input.getAttribute("aria-invalid")).toBe("true");
      const ids = input.getAttribute("aria-describedby")?.split(" ") ?? [];
      return ids.map((id) => document.getElementById(id)?.textContent).join(" ");
    };
    expect(errorOf(/Raison sociale/)).toContain("Saisissez au moins 2 caractères.");
    expect(errorOf(/Code client/)).toContain("Saisissez au plus 30 caractères.");
    expect(errorOf(/^ICE/)).toContain("L'ICE comporte exactement 15 chiffres");
    expect(errorOf(/E-mail/)).toContain("Saisissez une adresse e-mail valide.");
    expect(errorOf(/Téléphone/)).toContain("Saisissez au plus 30 caractères.");
    expect(errorOf(/Ville/)).toContain("Saisissez au plus 100 caractères.");
    expect(fake.requests.some((item) => item.method === "POST")).toBe(false);

    // Editing a field clears its own error only.
    fireEvent.change(field(/Raison sociale/), { target: { value: "Nouveau Client SARL" } });
    expect(field(/Raison sociale/).getAttribute("aria-invalid")).toBeNull();
    expect(field(/^ICE/).getAttribute("aria-invalid")).toBe("true");
  });

  it("requires the name and checks name length 200 and e-mail length 254", async () => {
    const { user } = renderApp({ signedInAs: demoUsers.rep, path: "/accounts/new" });
    const dialog = await screen.findByRole("dialog", { name: "Nouveau compte client" });
    const name = within(dialog).getByLabelText<HTMLInputElement>(/Raison sociale/);
    await user.click(screen.getByRole("button", { name: "Créer le compte" }));
    expect(within(dialog).getByRole("alert").textContent).toBe("Corrigez le champ signalé.");
    expect(within(dialog).getByText("Ce champ est obligatoire.")).toBeTruthy();
    expect(name.required).toBe(true);
    fireEvent.change(name, { target: { value: "x".repeat(201) } });
    fireEvent.change(within(dialog).getByLabelText(/E-mail/), {
      target: { value: `${"a".repeat(250)}@x.ma` },
    });
    await user.click(screen.getByRole("button", { name: "Créer le compte" }));
    expect(within(dialog).getByText("Saisissez au plus 200 caractères.")).toBeTruthy();
    expect(within(dialog).getByText("Saisissez au plus 254 caractères.")).toBeTruthy();
  });

  it("creates the account (headers, body), closes, announces it and shows it at the top of the list", async () => {
    const { user, fake } = renderApp({
      signedInAs: demoUsers.rep,
      path: "/accounts?search=sahara",
    });
    await findAccountsTable();
    const dialog = await openCreate(user);
    await user.paste("Zagora Négoce SARL");
    fireEvent.change(within(dialog).getByLabelText(/^ICE/), {
      target: { value: "000000000000099" },
    });
    fireEvent.change(within(dialog).getByLabelText(/Ville/), { target: { value: "  Zagora " } });
    await user.click(screen.getByRole("button", { name: "Créer le compte" }));

    await waitFor(() => {
      expect(screen.queryByRole("dialog")).toBeNull();
    });
    const post = fake.requests.find(
      (item) => item.method === "POST" && item.path === "/crm/accounts",
    );
    expect(post?.body).toEqual({
      name: "Zagora Négoce SARL",
      ice: "000000000000099",
      city: "Zagora",
      countryCode: "MA",
    });
    expect(post?.headers.get("Idempotency-Key")).toMatch(/^[0-9a-f-]{36}$/);
    expect(post?.headers.get("X-XSRF-TOKEN")).toMatch(/^fake-af-/);
    expect(post?.headers.get("X-Alias-Company")).toBe(atlas);
    expect(
      await screen.findByText(`Compte « ${isolateText("Zagora Négoce SARL")} » créé`),
    ).toBeTruthy();
    // Back to the full list (search cleared); the new account is first, marked "Nouveau".
    await waitFor(() => {
      expect(rowNames(screen.getByRole("table"))[0]).toBe("Zagora Négoce SARL");
    });
    expect(window.location.search).toBe("");
    const firstRow = only(within(screen.getByRole("table")).getAllByRole("row")[1]);
    expect(within(firstRow).getByText("Nouveau")).toBeTruthy();
    expect(fake.accountsOf(atlas).filter((a) => a.name === "Zagora Négoce SARL")).toHaveLength(1);
  });

  // D-39 (T09b): the same message whether the form or the server finds the character.
  it("refuses an invisible character before sending, and shows the server's refusal on the same field", async () => {
    const message = /contient un caractère non autorisé, parfois invisible/;
    const fake = createFakeApi();
    const { user } = renderApp({ fake, signedInAs: demoUsers.rep, path: "/accounts/new" });
    const dialog = await screen.findByRole("dialog", { name: "Nouveau compte client" });
    const code = within(dialog).getByLabelText(/Code client/);
    const submit = () => user.click(screen.getByRole("button", { name: "Créer le compte" }));
    await user.paste("Nouveau Client SARL");
    fireEvent.change(code, { target: { value: "CLI\u200B01" } });
    await submit();
    expect(within(dialog).getByText(message)).toBeTruthy();
    expect(document.activeElement).toBe(code);
    expect(fake.requests.some((item) => item.method === "POST")).toBe(false);

    fireEvent.change(code, { target: { value: "CLI-01" } });
    expect(within(dialog).queryByText(message)).toBeNull();
    fake.failNext(
      { method: "POST", path: "/crm/accounts" },
      {
        status: 400,
        problem: {
          type: "/problems/validation-failed",
          errors: [{ field: "code", messageKey: "validation.invalid_characters" }],
        },
      },
    );
    await submit();
    expect(await within(dialog).findByText(message)).toBeTruthy();
    expect(document.activeElement).toBe(code);
  });

  it("sends the phone without the direction controls of a copied number", async () => {
    const { user, fake } = renderApp({ signedInAs: demoUsers.rep, path: "/accounts/new" });
    const dialog = await screen.findByRole("dialog", { name: "Nouveau compte client" });
    await user.paste("Nouveau Client SARL");
    fireEvent.change(within(dialog).getByLabelText(/Téléphone/), {
      target: { value: "\u202A+212 522 00 00 00\u202C" },
    });
    await user.click(screen.getByRole("button", { name: "Créer le compte" }));
    await waitFor(() => {
      expect(fake.requests.some((item) => item.method === "POST")).toBe(true);
    });
    expect(fake.requests.find((item) => item.method === "POST")?.body).toEqual({
      name: "Nouveau Client SARL",
      phone: "+212 522 00 00 00",
      countryCode: "MA",
    });
  });

  it("explains an unreadable request (validation.malformed_body), not only 'values not valid'", async () => {
    const fake = createFakeApi();
    fake.failNext(
      { method: "POST", path: "/crm/accounts" },
      {
        status: 400,
        problem: {
          type: "/problems/validation-failed",
          messageKey: "validation.malformed_body",
        },
      },
    );
    const { user } = renderApp({ fake, signedInAs: demoUsers.rep, path: "/accounts/new" });
    const dialog = await screen.findByRole("dialog", { name: "Nouveau compte client" });
    await user.paste("Nouveau Client SARL");
    await user.click(screen.getByRole("button", { name: "Créer le compte" }));
    expect(await within(dialog).findByText(/n'a pas pu lire la demande/)).toBeTruthy();
  });

  describe("refused idempotency key (CR-4)", () => {
    const refusedKey = {
      status: 400,
      problem: {
        type: "/problems/validation-failed",
        messageKey: "validation.failed",
        errors: [{ field: "Idempotency-Key", messageKey: "validation.idempotency_key" }],
      },
    };
    const post = { method: "POST", path: "/crm/accounts" };

    async function fill(fake: ReturnType<typeof createFakeApi>) {
      const { user } = renderApp({ fake, signedInAs: demoUsers.rep, path: "/accounts/new" });
      const dialog = await screen.findByRole("dialog", { name: "Nouveau compte client" });
      await user.paste("Nouveau Client SARL");
      const submit = () => user.click(screen.getByRole("button", { name: "Créer le compte" }));
      const keys = () =>
        fake.requests
          .filter((item) => item.method === "POST" && item.path === post.path)
          .map((item) => item.headers.get("Idempotency-Key"));
      return { dialog, submit, keys };
    }

    it("sends a new key on the next try, with the values kept", async () => {
      const fake = createFakeApi();
      fake.failNext(post, refusedKey);
      const { dialog, submit, keys } = await fill(fake);
      await submit();
      expect(await within(dialog).findByText(/un nouvel identifiant sera utilisé/)).toBeTruthy();
      await submit();
      expect(
        await screen.findByText(`Compte « ${isolateText("Nouveau Client SARL")} » créé`),
      ).toBeTruthy();
      expect(new Set(keys()).size).toBe(2);
      expect(
        fake.accountsOf(atlas).filter((account) => account.name === "Nouveau Client SARL"),
      ).toHaveLength(1);
    });

    it.each([
      ["no answer", "network"],
      ["a server error", { status: 503, problem: { status: 503 } }],
    ] as const)(
      "keeps the key after %s: the first request may have been accepted",
      async (_label, failure) => {
        const fake = createFakeApi();
        fake.failNext(post, failure);
        const { dialog, submit, keys } = await fill(fake);
        await submit();
        await within(dialog).findByText(/Le compte n'a pas été créé/);
        fake.failNext(post, refusedKey);
        await submit();
        expect(await within(dialog).findByText(/Vérifiez la liste des comptes/)).toBeTruthy();
        await submit();
        await waitFor(() => {
          expect(keys()).toHaveLength(3);
        });
        expect(new Set(keys()).size).toBe(1);
      },
    );
  });

  it("maps server field errors (path + message key) onto the fields, unknown keys to a generic text", async () => {
    const fake = createFakeApi();
    fake.failNext(
      { method: "POST", path: "/crm/accounts" },
      {
        status: 400,
        problem: {
          type: "https://alias.example/problems/validation-failed",
          status: 400,
          errors: { Ice: ["validation.ice"], City: ["validation.somethingNew"] },
        },
      },
    );
    const { user } = renderApp({ fake, signedInAs: demoUsers.rep, path: "/accounts/new" });
    const dialog = await screen.findByRole("dialog", { name: "Nouveau compte client" });
    await user.paste("Nouveau Client SARL");
    await user.click(screen.getByRole("button", { name: "Créer le compte" }));
    expect(await within(dialog).findByText(/L'ICE comporte exactement 15 chiffres/)).toBeTruthy();
    expect(within(dialog).getByText("Cette valeur n'est pas valide.")).toBeTruthy();
    expect(document.activeElement).toBe(within(dialog).getByLabelText(/^ICE/));
    expect(screen.queryByText(/somethingNew/)).toBeNull();
  });

  it("shows a duplicate code (409) on the code field", async () => {
    const { user } = renderApp({ signedInAs: demoUsers.rep, path: "/accounts/new" });
    const dialog = await screen.findByRole("dialog", { name: "Nouveau compte client" });
    await user.paste("Nouveau Client SARL");
    fireEvent.change(within(dialog).getByLabelText(/Code client/), {
      target: { value: "SAH-0142" },
    });
    await user.click(screen.getByRole("button", { name: "Créer le compte" }));
    expect(
      await within(dialog).findByText(
        "Ce code est déjà utilisé par un autre compte de la société.",
      ),
    ).toBeTruthy();
    expect(document.activeElement).toBe(within(dialog).getByLabelText(/Code client/));
  });

  it("shows a type-only duplicate code 409 (no field error, no message key) on the code field (review M2)", async () => {
    const fake = createFakeApi();
    fake.failNext(
      { method: "POST", path: "/crm/accounts" },
      {
        status: 409,
        problem: { type: "https://alias.example/problems/duplicate-code", status: 409 },
      },
    );
    const { user } = renderApp({ fake, signedInAs: demoUsers.rep, path: "/accounts/new" });
    const dialog = await screen.findByRole("dialog", { name: "Nouveau compte client" });
    await user.paste("Nouveau Client SARL");
    await user.click(screen.getByRole("button", { name: "Créer le compte" }));
    expect(
      await within(dialog).findByText(
        "Ce code est déjà utilisé par un autre compte de la société.",
      ),
    ).toBeTruthy();
    expect(document.activeElement).toBe(within(dialog).getByLabelText(/Code client/));
  });

  it("stays where the user went when the drawer was closed during the create (review nit)", async () => {
    const fake = createFakeApi();
    const held = fake.hold({ method: "POST", path: "/crm/accounts" });
    const { user } = renderApp({ fake, signedInAs: demoUsers.rep, path: "/accounts/new" });
    await screen.findByRole("dialog", { name: "Nouveau compte client" });
    await user.paste("Nouveau Client SARL");
    await user.click(screen.getByRole("button", { name: "Créer le compte" }));
    await user.keyboard("{Escape}");
    await waitFor(() => {
      expect(screen.queryByRole("dialog")).toBeNull();
    });
    const record = "/accounts/0190f3a1-0000-7000-8000-000000000001";
    act(() => {
      window.history.pushState(null, "", record);
      window.dispatchEvent(new PopStateEvent("popstate"));
    });
    await screen.findByRole("dialog", { name: "Sahara Emballages SA" });
    act(() => {
      held.release();
    });
    expect(
      await screen.findByText(`Compte « ${isolateText("Nouveau Client SARL")} » créé`),
    ).toBeTruthy();
    expect(window.location.pathname).toBe(record);
    expect(screen.getByRole("dialog", { name: "Sahara Emballages SA" })).toBeTruthy();
  });

  it("keeps the entries and the Idempotency-Key when retrying after a network failure (one account)", async () => {
    const fake = createFakeApi();
    fake.failNext({ method: "POST", path: "/crm/accounts" }, "network");
    const { user } = renderApp({ fake, signedInAs: demoUsers.rep, path: "/accounts/new" });
    const dialog = await screen.findByRole("dialog", { name: "Nouveau compte client" });
    await user.paste("Nouveau Client SARL");
    const submit = screen.getByRole("button", { name: "Créer le compte" });
    await user.click(submit);
    expect(await within(dialog).findByText(/le serveur est injoignable/)).toBeTruthy();
    expect(within(dialog).getByLabelText<HTMLInputElement>(/Raison sociale/).value).toBe(
      "Nouveau Client SARL",
    );
    await user.click(submit);
    await waitFor(() => {
      expect(screen.queryByRole("dialog")).toBeNull();
    });
    const posts = fake.requests.filter(
      (item) => item.method === "POST" && item.path === "/crm/accounts",
    );
    expect(posts).toHaveLength(2);
    expect(posts[1]?.headers.get("Idempotency-Key")).toBe(posts[0]?.headers.get("Idempotency-Key"));
    expect(fake.accountsOf(atlas).filter((a) => a.name === "Nouveau Client SARL")).toHaveLength(1);
  });

  it("uses a new key when the values change after a failure", async () => {
    const fake = createFakeApi();
    fake.failNext({ method: "POST", path: "/crm/accounts" }, "network");
    const { user } = renderApp({ fake, signedInAs: demoUsers.rep, path: "/accounts/new" });
    const dialog = await screen.findByRole("dialog", { name: "Nouveau compte client" });
    await user.paste("Nouveau Client SARL");
    await user.click(screen.getByRole("button", { name: "Créer le compte" }));
    await within(dialog).findByText(/le serveur est injoignable/);
    fireEvent.change(within(dialog).getByLabelText(/Ville/), { target: { value: "Fès" } });
    await user.click(screen.getByRole("button", { name: "Créer le compte" }));
    await waitFor(() => {
      expect(screen.queryByRole("dialog")).toBeNull();
    });
    const keys = fake.requests
      .filter((item) => item.method === "POST" && item.path === "/crm/accounts")
      .map((item) => item.headers.get("Idempotency-Key"));
    expect(keys[0]).not.toBe(keys[1]);
  });

  it.each([
    [
      { status: 409, problem: { type: "/problems/idempotency-request-in-flight" } },
      /encore en cours/,
    ],
    [
      { status: 422, problem: { type: "/problems/idempotency-key-reused" } },
      /n'a pas pu être confirmée/,
    ],
    [{ status: 403, problem: { status: 403 } }, /ne permet plus de créer/],
    [{ status: 500, problem: { traceId: "00-trace-7" } }, /Référence pour le support : 00-trace-7/],
  ] as const)("explains a request problem %#", async (failure, message) => {
    const fake = createFakeApi();
    fake.failNext({ method: "POST", path: "/crm/accounts" }, failure);
    const { user } = renderApp({ fake, signedInAs: demoUsers.rep, path: "/accounts/new" });
    const dialog = await screen.findByRole("dialog", { name: "Nouveau compte client" });
    await user.paste("Nouveau Client SARL");
    await user.click(screen.getByRole("button", { name: "Créer le compte" }));
    expect(await within(dialog).findByText(message)).toBeTruthy();
    expect(screen.getByRole("dialog")).toBeTruthy();
  });

  it("explains an unexpected server problem by its type, with the reference (internal-error)", async () => {
    const fake = createFakeApi();
    fake.failNext(
      { method: "POST", path: "/crm/accounts" },
      {
        status: 500,
        problem: {
          type: "/problems/internal-error",
          messageKey: "error.internal_error",
          traceId: "00-t-500",
        },
      },
    );
    const { user } = renderApp({ fake, signedInAs: demoUsers.rep, path: "/accounts/new" });
    const dialog = await screen.findByRole("dialog", { name: "Nouveau compte client" });
    await user.paste("Serveur Erreur SARL");
    await user.click(screen.getByRole("button", { name: "Créer le compte" }));
    const alert = await within(dialog).findByText(
      "Le compte n'a pas été créé. Réessayez dans quelques instants.",
    );
    const box = only(alert.parentElement ?? undefined);
    expect(within(box).getByText(/Le serveur a rencontré une erreur/)).toBeTruthy();
    expect(within(box).getByText(/00-t-500/)).toBeTruthy();
  });

  it("works in Arabic, right-to-left, with no serious axe violation", async () => {
    const { user } = renderApp({ signedInAs: demoUsers.rep, path: "/accounts/new", locale: "ar" });
    const dialog = await screen.findByRole("dialog", { name: "حساب عميل جديد" });
    expect(document.documentElement.dir).toBe("rtl");
    expect(within(dialog).getByLabelText(/^ICE/).getAttribute("dir")).toBe("ltr");
    expect(within(dialog).getByRole("option", { name: "المغرب" })).toBeTruthy();
    await user.click(screen.getByRole("button", { name: "إنشاء الحساب" }));
    expect(within(dialog).getByText("هذا الحقل مطلوب.")).toBeTruthy();
    await expectNoSeriousA11yViolations(dialog);
  });

  it("uses the Arabic plural forms in length messages (review F5)", async () => {
    const { user } = renderApp({ signedInAs: demoUsers.rep, path: "/accounts/new", locale: "ar" });
    const dialog = await screen.findByRole("dialog", { name: "حساب عميل جديد" });
    // Form order: name, code, ICE, e-mail, phone, city.
    const [name, code, , , , city] = within(dialog).getAllByRole("textbox");
    fireEvent.change(only(name), { target: { value: "A" } });
    fireEvent.change(only(code), { target: { value: "C".repeat(31) } });
    fireEvent.change(only(city), { target: { value: "v".repeat(101) } });
    await user.click(screen.getByRole("button", { name: "إنشاء الحساب" }));
    expect(within(dialog).getByText("أدخل حرفين على الأقل.")).toBeTruthy(); // 2: dual
    expect(within(dialog).getByText("أدخل 30 حرفًا على الأكثر.")).toBeTruthy(); // 30: many
    expect(within(dialog).getByText("أدخل 100 حرف على الأكثر.")).toBeTruthy(); // 100: other
  });
});

describe("long names (QA F2: no horizontal page overflow)", () => {
  // jsdom has no layout: the classes that prevent the overflow are asserted here; the browser run (T09)
  // measures scrollWidth.
  const longName = `Anfa ${"Anti".repeat(39)}constitutionnellement Marocaine SARL`;

  it("caps and truncates the name column, with the full name available, and wraps it in the record", async () => {
    const data = demoData();
    const accounts = data.accounts.map((account) =>
      account.name === "Anfa Conseil SARL" ? { ...account, name: longName } : account,
    );
    const fake = createFakeApi({ ...data, accounts });
    const { user } = renderApp({ fake, signedInAs: demoUsers.rep });
    const table = await findAccountsTable();
    const link = within(table).getByRole("link", { name: longName });
    // The name itself is cut, at its own end, and has the tooltip (T09b); the link shrinks to let it.
    const shown = only(link.querySelector("bdi") ?? undefined);
    expect(shown.textContent).toBe(longName);
    expect(shown.title).toBe(longName);
    expect(shown.className).toMatch(/\btruncate\b/);
    expect(link.className).toMatch(/\bmin-w-0\b/);
    expect(link.closest("span.max-w-\\(--alias-table-name-max-width\\)")).not.toBeNull();
    expect(table.closest("[class*='overflow-x-auto']")?.className).toMatch(/\brelative\b/);
    await user.click(link);
    const dialog = await screen.findByRole("dialog", { name: longName });
    expect(within(dialog).getByRole("heading", { name: longName }).className).toMatch(
      /\bwrap-anywhere\b/,
    );
  });
});

describe("direction of user data (T09b)", () => {
  const arabicName = "\u0634\u0631\u0643\u0629 \u0627\u0644\u0623\u0637\u0644\u0633 (SARL)";
  const arabicCity = "\u0627\u0644\u0631\u0628\u0627\u0637";

  it("isolates the name and city of an account in the list, the cards and the record", async () => {
    const data = demoData();
    const accounts = data.accounts.map((account) =>
      account.name === "Anfa Conseil SARL"
        ? { ...account, name: arabicName, city: arabicCity }
        : account,
    );
    const fake = createFakeApi({ ...data, accounts });
    const { user } = renderApp({ fake, signedInAs: demoUsers.rep, path: "/accounts?search=sarl" });
    const table = await findAccountsTable();
    // Every place that shows the value: alone in <bdi>, or isolated inside the sentence.
    for (const value of [arabicName, arabicCity]) {
      const shown = screen.getAllByText((text) => text.includes(value));
      expect(shown.length).toBeGreaterThan(1);
      for (const element of shown) {
        expect(element.tagName === "BDI" || element.textContent.includes(isolateText(value))).toBe(
          true,
        );
      }
    }
    await user.click(within(table).getByRole("link", { name: arabicName }));
    const dialog = await screen.findByRole("dialog", { name: arabicName });
    expect(within(dialog).getByText(arabicName).tagName).toBe("BDI");
    expect(within(dialog).getByText(arabicCity).tagName).toBe("BDI");
    expect(within(dialog).getByText(`${isolateText(arabicCity)}, Maroc`)).toBeTruthy();
  });

  // CR-1: the icon follows the page and the padding follows the text, so the room is reserved on both sides.
  it.each([
    ["fr", arabicCity],
    ["ar", "Rabat"],
  ] as const)("keeps the search icon clear of the text, [%s] with %s", async (locale, text) => {
    renderApp({ signedInAs: demoUsers.rep, locale });
    const search = await screen.findByRole("searchbox");
    fireEvent.change(search, { target: { value: text } });
    expect(search.getAttribute("dir")).toBe("auto");
    const classes = search.className.split(/\s+/);
    expect(classes).toContain("px-9");
    expect(classes.filter((name) => /^(ps|pe|pl|pr)-|^px-3$/.test(name))).toEqual([]);
  });

  it("lets the typed text set the direction of the free-text fields; an empty field follows the page", async () => {
    renderApp({ signedInAs: demoUsers.rep, path: "/accounts/new" });
    const dialog = await screen.findByRole("dialog", { name: "Nouveau compte client" });
    for (const label of [/Raison sociale/, /Ville/]) {
      const input = within(dialog).getByLabelText(label);
      expect(input.hasAttribute("dir")).toBe(false);
      fireEvent.change(input, { target: { value: arabicName } });
      expect(input.getAttribute("dir")).toBe("auto");
    }
  });
});

describe("account record", () => {
  it("opens from the list, shows the §3 fields and returns focus to the link on close", async () => {
    const { user, fake } = renderApp({ signedInAs: demoUsers.rep });
    const table = await findAccountsTable();
    const link = within(table).getByRole("link", { name: "Sahara Emballages SA" });
    await user.click(link);
    const dialog = await screen.findByRole("dialog", { name: "Sahara Emballages SA" });
    expect(window.location.pathname).toMatch(/^\/accounts\/0190f3a1-/);
    expect(within(dialog).getByText("SAH-0142")).toBeTruthy();
    expect(within(dialog).getByText("000000000000001")).toBeTruthy();
    expect(within(dialog).getByText(`${isolateText("Casablanca")}, Maroc`)).toBeTruthy();
    expect(within(dialog).getByText("Saisi dans ALIAS")).toBeTruthy();
    expect(fake.requests.at(-1)?.path).toMatch(/^\/crm\/accounts\/0190f3a1-/);
    await expectNoSeriousA11yViolations(dialog);
    await user.click(within(dialog).getByRole("button", { name: "Fermer le panneau" }));
    await waitFor(() => {
      expect(screen.queryByRole("dialog")).toBeNull();
    });
    expect(window.location.pathname).toBe("/accounts");
    expect(document.activeElement).toBe(link);
  });

  it.each([
    ["compta@sahara.example", true],
    ["compta@sahara.example?subject=x", false],
    ["pas une adresse", false],
  ] as const)(
    "links the e-mail %s only when it passes the §3 rule (T08-S3)",
    async (email, link) => {
      const data = demoData();
      const accounts = data.accounts.map((account) =>
        account.name === "Sahara Emballages SA" ? { ...account, email } : account,
      );
      const fake = createFakeApi({ ...data, accounts });
      renderApp({
        fake,
        signedInAs: demoUsers.rep,
        path: "/accounts/0190f3a1-0000-7000-8000-000000000001",
      });
      const dialog = await screen.findByRole("dialog", { name: "Sahara Emballages SA" });
      expect(within(dialog).getByText(email)).toBeTruthy();
      const anchor = within(dialog).queryByRole("link", { name: email });
      if (link) expect(anchor?.getAttribute("href")).toBe(`mailto:${email}`);
      else expect(anchor).toBeNull();
    },
  );

  it("shows 'not found' for another company's account (404, AT-M1-06)", async () => {
    renderApp({
      signedInAs: demoUsers.rep,
      path: "/accounts/0190f3a1-0000-7000-8000-0000000005a1",
    });
    const dialog = await screen.findByRole("dialog", { name: "Compte introuvable" });
    expect(
      within(dialog).getByText("Ce compte n'existe pas ou n'appartient pas à la société active."),
    ).toBeTruthy();
  });

  it("shows permission denied in the record when the API answers 403 (review L2d)", async () => {
    const fake = createFakeApi();
    fake.failNext(
      { path: "/crm/accounts/0190f3a1-0000-7000-8000-000000000001" },
      { status: 403, problem: { status: 403 } },
    );
    renderApp({
      fake,
      signedInAs: demoUsers.rep,
      path: "/accounts/0190f3a1-0000-7000-8000-000000000001",
    });
    const dialog = await screen.findByRole("dialog");
    expect(await within(dialog).findByRole("heading", { name: "Accès non autorisé" })).toBeTruthy();
    expect(within(dialog).queryByText("SAH-0142")).toBeNull();
  });

  it("treats a malformed id as an unknown page, without calling the API", async () => {
    const { fake } = renderApp({ signedInAs: demoUsers.rep, path: "/accounts/not-an-id" });
    expect(await screen.findByRole("heading", { name: "Page introuvable" })).toBeTruthy();
    expect(fake.requests.some((item) => item.path.startsWith("/crm/accounts/"))).toBe(false);
  });
});

describe("company switcher (ADR-0004)", () => {
  it("switches the active company: new header, other accounts, open record closed, remembered", async () => {
    const extra: FakeAccount = {
      ...only(demoData().accounts.at(-1)),
      id: "0190f3a1-0000-7000-8000-0000000005a2",
      name: "Oasis Tapis SA",
    };
    const fake = createFakeApi({ ...demoData(), accounts: [...demoData().accounts, extra] });
    fake.setRoles(demoUsers.multi.id, demoCompanies.oasis.id, ["ReadOnly"]);
    const { user } = renderApp({
      fake,
      signedInAs: demoUsers.multi,
      path: "/accounts/0190f3a1-0000-7000-8000-000000000001",
    });
    await screen.findByRole("dialog", { name: "Sahara Emballages SA" });
    await user.keyboard("{Escape}");
    await findAccountsTable();

    screen.getByRole("button", { name: "AD – Atlas Démo SARL, changer de société" }).focus();
    await user.keyboard("{Enter}");
    const menu = screen.getByRole("menu");
    expect(within(menu).getByText("Lecture seule")).toBeTruthy();
    await user.click(within(menu).getByRole("menuitemradio", { name: /Oasis Démo SA/ }));

    await waitFor(() => {
      expect(rowNames(screen.getByRole("table"))).toEqual(["Draa Services SARL", "Oasis Tapis SA"]);
    });
    expect(fake.requests.at(-1)?.headers.get("X-Alias-Company")).toBe(demoCompanies.oasis.id);
    expect(screen.getByText(`Société active : ${isolateText("Oasis Démo SA")}`)).toBeTruthy();
    // ReadOnly in Oasis: no create action there.
    expect(screen.queryByRole("link", { name: "Nouveau compte" })).toBeNull();
    expect(window.localStorage.getItem(`alias.crm.company:${demoUsers.multi.id}`)).toBe(
      demoCompanies.oasis.id,
    );
  });

  it("closes an open record when the company changes from the shell (review L2b)", async () => {
    renderApp({
      signedInAs: demoUsers.multi,
      path: "/accounts/0190f3a1-0000-7000-8000-000000000001",
    });
    await screen.findByRole("dialog", { name: "Sahara Emballages SA" });
    // The sheet is modal; the shell's switcher is driven directly (as another input path would).
    const trigger = screen.getByRole("button", { name: /, changer de société$/, hidden: true });
    fireEvent.keyDown(trigger, { key: "Enter" });
    const oasis = await screen.findByRole("menuitemradio", { name: /Oasis Démo SA/, hidden: true });
    fireEvent.click(oasis);
    await waitFor(() => {
      expect(screen.queryByRole("dialog", { name: "Sahara Emballages SA" })).toBeNull();
    });
    expect(window.location.pathname).toBe("/accounts");
    await waitFor(() => {
      expect(rowNames(screen.getByRole("table"))).toEqual(["Draa Services SARL"]);
    });
  });
});
