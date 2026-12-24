// T07b/T08: sign-in (T03 contract), session expiry, sign-out, start-up states, language and density.
import {
  createFakeApi,
  demoCompanies,
  demoPassphrase,
  demoUsers,
} from "@alias/api-client/fixtures";
import { act, screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { expectNoSeriousA11yViolations, findAccountsTable, renderApp } from "./test/render";

const generic = "Adresse e-mail ou mot de passe incorrect, ou compte momentanément indisponible.";

/** Keyboard only: focus, paste (as a password manager or the clipboard does), Tab, paste, Enter. */
async function signInWithKeyboard(
  user: ReturnType<typeof renderApp>["user"],
  email: string,
  password: string,
) {
  const emailInput = await screen.findByLabelText(/Adresse e-mail/);
  emailInput.focus();
  await user.paste(email);
  await user.tab();
  expect(document.activeElement).toBe(screen.getByLabelText(/^Mot de passe/));
  await user.paste(password);
  await user.keyboard("{Enter}");
}

describe("start-up", () => {
  it("shows the French sign-in page, left-to-right, when there is no session (probe 401)", async () => {
    const { fake } = renderApp();
    expect(await screen.findByRole("heading", { level: 1, name: "Connexion" })).toBeTruthy();
    expect(document.documentElement.lang).toBe("fr");
    expect(document.documentElement.dir).toBe("ltr");
    expect(document.title).toBe("Connexion | ALIAS CRM");
    expect(fake.requests.map((request) => `${request.method} ${request.path}`)).toEqual([
      "GET /auth/me",
    ]);
    // No "session expired" notice on a first visit.
    expect(screen.queryByText(/Votre session a expiré/)).toBeNull();
    await expectNoSeriousA11yViolations();
  });

  it("goes straight to the accounts when the session cookie is valid", async () => {
    renderApp({ signedInAs: demoUsers.rep, path: "/" });
    await findAccountsTable();
    expect(screen.getByRole("heading", { level: 1, name: "Comptes clients" })).toBeTruthy();
    expect(window.location.pathname).toBe("/accounts");
  });

  it("explains that the server cannot be reached and retries on request", async () => {
    const fake = createFakeApi();
    fake.failNext({ path: "/auth/me" }, "network");
    const { user } = renderApp({ fake });
    expect(await screen.findByRole("heading", { name: "ALIAS CRM ne répond pas" })).toBeTruthy();
    expect(screen.getByText(/Le serveur est injoignable/)).toBeTruthy();
    await user.click(screen.getByRole("button", { name: "Réessayer" }));
    expect(await screen.findByRole("heading", { level: 1, name: "Connexion" })).toBeTruthy();
  });
});

describe("sign-in (T03 contract)", () => {
  it("signs in with the keyboard only and sends { userName, password } without antiforgery", async () => {
    const { user, fake } = renderApp();
    await screen.findByRole("heading", { level: 1, name: "Connexion" });
    // Tab order from the top: language switcher, e-mail, password, show password, submit.
    await user.tab();
    expect(document.activeElement).toBe(
      screen.getByRole("button", { name: /, changer de langue$/ }),
    );
    await user.tab();
    expect(document.activeElement).toBe(screen.getByLabelText(/Adresse e-mail/));
    await user.keyboard(demoUsers.rep.email);
    await user.tab();
    await user.keyboard(demoPassphrase);
    await user.tab();
    expect(document.activeElement).toBe(
      screen.getByRole("button", { name: "Afficher le mot de passe" }),
    );
    await user.tab();
    expect(document.activeElement).toBe(screen.getByRole("button", { name: "Se connecter" }));
    await user.keyboard("{Enter}");
    await findAccountsTable();
    const login = fake.requests.find((request) => request.path === "/auth/login");
    expect(login?.body).toEqual({ userName: demoUsers.rep.email, password: demoPassphrase });
    expect(login?.credentials).toBe("same-origin");
    expect(login?.headers.has("X-XSRF-TOKEN")).toBe(false);
    // After sign-in, /auth/me is loaded and the user is shown in the header.
    expect(fake.requests.filter((request) => request.path === "/auth/me")).toHaveLength(2);
    expect(screen.getByRole("button", { name: /^YB – Yasmine Benali, / })).toBeTruthy();
  });

  it("asks for the missing fields first, without calling the server", async () => {
    const { user, fake } = renderApp();
    await user.click(await screen.findByRole("button", { name: "Se connecter" }));
    const email = screen.getByLabelText(/Adresse e-mail/);
    expect(email.getAttribute("aria-invalid")).toBe("true");
    expect(document.activeElement).toBe(email);
    expect(screen.getAllByText("Ce champ est obligatoire.")).toHaveLength(2);
    expect(fake.requests.some((request) => request.path === "/auth/login")).toBe(false);
  });

  it("gives one generic message for a wrong password, an unknown user and a locked account", async () => {
    const { user } = renderApp();
    await signInWithKeyboard(user, demoUsers.rep.email, "wrong pass phrase");
    const alert = await screen.findByRole("alert");
    await waitFor(() => {
      expect(alert.textContent).toBe(generic);
    });
    const password = screen.getByLabelText<HTMLInputElement>(/^Mot de passe/);
    expect(password.value).toBe("");
    expect(document.activeElement).toBe(password);

    // Four more failures lock the account (ADR-0005: 5); then even the right pass phrase gets the same text.
    for (let attempt = 0; attempt < 4; attempt += 1) {
      await user.paste("wrong pass phrase");
      await user.keyboard("{Enter}");
      await waitFor(() => {
        expect(screen.getByRole("alert").textContent).toBe(generic);
      });
    }
    await user.paste(demoPassphrase);
    await user.keyboard("{Enter}");
    await waitFor(() => {
      expect(screen.getByRole("alert").textContent).toBe(generic);
    });
    expect(screen.queryByText(/bloqué|verrouillé|tentatives/)).toBeNull();
  });

  it("shows the generic 'too many attempts' message on 429", async () => {
    const fake = createFakeApi();
    fake.failNext({ path: "/auth/login" }, { status: 429, headers: { "Retry-After": "60" } });
    const { user } = renderApp({ fake });
    await signInWithKeyboard(user, demoUsers.rep.email, demoPassphrase);
    await waitFor(() => {
      expect(screen.getByRole("alert").textContent).toBe(
        "Trop de tentatives de connexion. Patientez quelques minutes avant de réessayer.",
      );
    });
  });

  it("explains an unexpected sign-in failure by its problem type (415 unsupported-media-type)", async () => {
    const fake = createFakeApi();
    fake.failNext(
      { path: "/auth/login" },
      {
        status: 415,
        problem: {
          type: "/problems/unsupported-media-type",
          messageKey: "request.unsupported_media_type",
        },
      },
    );
    const { user } = renderApp({ fake });
    await signInWithKeyboard(user, demoUsers.rep.email, demoPassphrase);
    await waitFor(() => {
      expect(screen.getByRole("alert").textContent).toBe(
        "La connexion n'a pas abouti. Réessayez dans quelques instants." +
          "Le serveur n'accepte pas le format de la demande. Rechargez la page, puis réessayez.",
      );
    });
  });

  it("keeps the button focusable and busy while signing in", async () => {
    const fake = createFakeApi();
    const held = fake.hold({ path: "/auth/login" });
    const { user } = renderApp({ fake });
    await signInWithKeyboard(user, demoUsers.rep.email, demoPassphrase);
    const button = screen.getByRole("button", { name: "Se connecter" });
    expect(button.getAttribute("aria-busy")).toBe("true");
    expect(button.getAttribute("aria-disabled")).toBe("true");
    act(() => {
      held.release();
    });
    await findAccountsTable();
  });

  it("reports a network failure during sign-in", async () => {
    const fake = createFakeApi();
    fake.failNext({ path: "/auth/login" }, "network");
    const { user } = renderApp({ fake });
    await signInWithKeyboard(user, demoUsers.rep.email, demoPassphrase);
    await waitFor(() => {
      expect(screen.getByRole("alert").textContent).toMatch(/Le serveur est injoignable/);
    });
  });

  it("works in Arabic, right-to-left, with no serious axe violation", async () => {
    renderApp({ locale: "ar" });
    expect(await screen.findByRole("heading", { level: 1, name: "تسجيل الدخول" })).toBeTruthy();
    expect(document.documentElement.dir).toBe("rtl");
    expect(screen.getByLabelText(/البريد الإلكتروني/).getAttribute("dir")).toBe("ltr");
    await expectNoSeriousA11yViolations();
  });

  it("lets password managers fill the form and shows the password on request", async () => {
    const { user } = renderApp();
    const email = await screen.findByLabelText(/Adresse e-mail/);
    const password = screen.getByLabelText<HTMLInputElement>(/^Mot de passe/);
    expect(email.getAttribute("autocomplete")).toBe("username");
    expect(password.getAttribute("autocomplete")).toBe("current-password");
    const toggle = screen.getByRole("button", { name: "Afficher le mot de passe" });
    await user.click(toggle);
    expect(password.type).toBe("text");
    expect(
      screen.getByRole("button", { name: "Masquer le mot de passe" }).getAttribute("aria-pressed"),
    ).toBe("true");
  });
});

describe("session", () => {
  it("returns to sign-in with 'session expired' on a 401, then back to the same page", async () => {
    const { user, fake } = renderApp({ signedInAs: demoUsers.rep, path: "/accounts?page=2" });
    await findAccountsTable();
    fake.expireSession();
    await user.click(screen.getByRole("button", { name: /Page précédente/ }));
    expect(await screen.findByText(/Votre session a expiré/)).toBeTruthy();
    await signInWithKeyboard(user, demoUsers.rep.email, demoPassphrase);
    await findAccountsTable();
    expect(window.location.search).toBe("");
    expect(window.location.pathname).toBe("/accounts");
  });

  it("after expiry on ?page=2, signing in returns to ?page=2 (review L2a)", async () => {
    const { user, fake } = renderApp({ signedInAs: demoUsers.rep });
    await findAccountsTable();
    fake.expireSession();
    await user.click(screen.getByRole("button", { name: /Page suivante/ }));
    expect(await screen.findByText(/Votre session a expiré/)).toBeTruthy();
    expect(window.location.search).toBe("?page=2");
    await signInWithKeyboard(user, demoUsers.rep.email, demoPassphrase);
    await waitFor(() => {
      expect(within(screen.getByRole("table")).getAllByRole("row")).toHaveLength(4);
    });
    expect(window.location.pathname + window.location.search).toBe("/accounts?page=2");
  });

  it("after expiry while opening a record, signing in returns to that record (review L2a)", async () => {
    const { user, fake } = renderApp({ signedInAs: demoUsers.rep });
    const table = await findAccountsTable();
    fake.expireSession();
    await user.click(within(table).getByRole("link", { name: "Sahara Emballages SA" }));
    expect(await screen.findByText(/Votre session a expiré/)).toBeTruthy();
    const record = window.location.pathname;
    expect(record).toMatch(/^\/accounts\/0190f3a1-/);
    await signInWithKeyboard(user, demoUsers.rep.email, demoPassphrase);
    expect(await screen.findByRole("dialog", { name: "Sahara Emballages SA" })).toBeTruthy();
    expect(window.location.pathname).toBe(record);
  });

  it("signs out from the user menu with the antiforgery token", async () => {
    const { user, fake } = renderApp({ signedInAs: demoUsers.rep });
    await findAccountsTable();
    screen.getByRole("button", { name: /^YB – Yasmine Benali, / }).focus();
    await user.keyboard("{Enter}");
    await user.click(
      within(screen.getByRole("menu")).getByRole("menuitem", { name: "Se déconnecter" }),
    );
    expect(await screen.findByRole("heading", { level: 1, name: "Connexion" })).toBeTruthy();
    const logout = fake.requests.find((request) => request.path === "/auth/logout");
    expect(logout?.headers.get("X-XSRF-TOKEN")).toMatch(/^fake-af-/);
    expect(fake.signedInUserId()).toBeUndefined();
    expect(screen.queryByText(/Votre session a expiré/)).toBeNull();
  });

  it("forgets the remembered company on sign-out, keeps the density preference (T08-S1)", async () => {
    const companyKey = `alias.crm.company:${demoUsers.multi.id}`;
    const densityKey = `alias.ui.density:${demoUsers.multi.id}`;
    window.localStorage.setItem(companyKey, demoCompanies.oasis.id);
    window.localStorage.setItem(densityKey, "compact");
    const { user } = renderApp({ signedInAs: demoUsers.multi });
    await findAccountsTable();
    screen.getByRole("button", { name: /^NB – Nadia Berrada, / }).focus();
    await user.keyboard("{Enter}");
    await user.click(
      within(screen.getByRole("menu")).getByRole("menuitem", { name: "Se déconnecter" }),
    );
    await screen.findByRole("heading", { level: 1, name: "Connexion" });
    expect(window.localStorage.getItem(companyKey)).toBeNull();
    expect(window.localStorage.getItem(densityKey)).toBe("compact");
  });

  it("ignores a remembered company that is not one of the user's memberships", async () => {
    window.localStorage.setItem(`alias.crm.company:${demoUsers.rep.id}`, demoCompanies.oasis.id);
    const { fake } = renderApp({ signedInAs: demoUsers.rep });
    await findAccountsTable();
    const list = fake.requests.filter((request) => request.path === "/crm/accounts");
    expect(list.length).toBeGreaterThan(0);
    for (const request of list) {
      expect(request.headers.get("X-Alias-Company")).toBe(demoCompanies.atlas.id);
    }
  });

  it("keeps no token or session data in web storage (only display preferences)", async () => {
    const { user } = renderApp();
    await signInWithKeyboard(user, demoUsers.multi.email, demoPassphrase);
    await findAccountsTable();
    const keys = Object.keys(window.localStorage);
    for (const key of keys) expect(key).toMatch(/^alias\.(ui\.density|crm\.company):/);
    expect(window.sessionStorage.length).toBe(0);
    const values = keys.map((key) => window.localStorage.getItem(key) ?? "").join(" ");
    expect(values).not.toMatch(/fake-af|synthetic demo only|@/);
  });
});

describe("shell", () => {
  it("switches to Arabic right-to-left with the keyboard and keeps the page", async () => {
    const { user } = renderApp({ signedInAs: demoUsers.rep });
    await findAccountsTable();
    screen.getByRole("button", { name: /, changer de langue$/ }).focus();
    await user.keyboard("{Enter}{ArrowDown}{ArrowDown}{Enter}");
    await waitFor(() => {
      expect(document.documentElement.dir).toBe("rtl");
    });
    expect(screen.getByRole("heading", { level: 1, name: "حسابات العملاء" })).toBeTruthy();
    expect(document.activeElement).toBe(screen.getByRole("button", { name: /تغيير اللغة/ }));
  });

  it("remembers the compact density per signed-in user", async () => {
    const { user, unmount } = renderApp({ signedInAs: demoUsers.rep });
    await findAccountsTable();
    screen.getByRole("button", { name: /^YB – Yasmine Benali, / }).focus();
    await user.keyboard("{Enter}{ArrowDown}{Enter}");
    expect(screen.getByRole("banner").parentElement?.dataset["density"]).toBe("compact");
    expect(window.localStorage.getItem(`alias.ui.density:${demoUsers.rep.id}`)).toBe("compact");
    unmount();
    renderApp({ signedInAs: demoUsers.rep });
    await findAccountsTable();
    expect(screen.getByRole("banner").parentElement?.dataset["density"]).toBe("compact");
  });

  it("names the product next to the wordmark and has no serious axe violation", async () => {
    renderApp({ signedInAs: demoUsers.rep });
    await findAccountsTable();
    expect(screen.getByRole("link", { name: "ALIAS CRM — accueil" })).toBeTruthy();
    expect(screen.getByRole("banner").dataset["surface"]).toBe("ink");
    await expectNoSeriousA11yViolations();
  });

  it("shows a 'page not found' state for an unknown path", async () => {
    renderApp({ signedInAs: demoUsers.rep, path: "/nowhere" });
    expect(await screen.findByRole("heading", { name: "Page introuvable" })).toBeTruthy();
    expect(
      screen.getByRole("link", { name: "Aller aux comptes clients" }).getAttribute("href"),
    ).toBe("/accounts");
  });

  it("explains when the user belongs to no company", async () => {
    renderApp({ signedInAs: demoUsers.none });
    expect(await screen.findByRole("heading", { name: "Aucune société associée" })).toBeTruthy();
  });

  // QA round 4 L2 (axe page-has-heading-one): each full-page state has an h1 and its own title.
  it.each([
    ["fr", "Page introuvable", "Page introuvable | ALIAS CRM"],
    ["en", "Page not found", "Page not found | ALIAS CRM"],
    ["ar", "الصفحة غير موجودة", "الصفحة غير موجودة | ALIAS CRM"],
  ] as const)(
    "[%s] the not-found page has an h1 and a localized title",
    async (locale, h1, title) => {
      renderApp({ signedInAs: demoUsers.rep, path: "/nowhere", locale });
      expect(await screen.findByRole("heading", { level: 1, name: h1 })).toBeTruthy();
      expect(document.title).toBe(title);
      await expectNoSeriousA11yViolations();
    },
  );

  it.each([
    ["fr", "Aucune société associée", "Aucune société associée | ALIAS CRM"],
    ["en", "No company assigned", "No company assigned | ALIAS CRM"],
    ["ar", "لا توجد شركة مرتبطة", "لا توجد شركة مرتبطة | ALIAS CRM"],
  ] as const)(
    "[%s] the no-company page has an h1 and a localized title",
    async (locale, h1, title) => {
      renderApp({ signedInAs: demoUsers.none, locale });
      expect(await screen.findByRole("heading", { level: 1, name: h1 })).toBeTruthy();
      expect(document.title).toBe(title);
      await expectNoSeriousA11yViolations();
    },
  );
});
