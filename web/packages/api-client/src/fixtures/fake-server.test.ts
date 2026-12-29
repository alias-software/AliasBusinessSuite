import { describe, expect, it } from "vitest";
import { createApiClient } from "../client";
import { isApiError, type ApiError } from "../errors";
import { createFakeApi, demoCompanies, demoPassphrase, demoUsers, fakeApiMarker } from "./index";

async function failure(promise: Promise<unknown>): Promise<ApiError> {
  try {
    await promise;
  } catch (error) {
    if (isApiError(error)) return error;
    throw error;
  }
  throw new Error("expected a failure");
}

async function signedIn(email: string = demoUsers.rep.email) {
  const fake = createFakeApi();
  const client = createApiClient({ fetch: fake.fetch });
  await client.login({ userName: email, password: demoPassphrase });
  client.setCompany(demoCompanies.atlas.id);
  return { fake, client };
}

// The fake must follow the §4 contract the real API will implement; these tests keep it honest.
describe("fake CRM API (dev/test only)", () => {
  it("marks every response", async () => {
    const fake = createFakeApi();
    const response = await fake.fetch("/api/v1/auth/me", {});
    expect(response.status).toBe(401);
    expect(response.headers.get(fakeApiMarker)).toBe("1");
  });

  it("signs in and returns the memberships with the permissions of each role", async () => {
    const { client } = await signedIn(demoUsers.multi.email);
    const me = await client.me();
    expect(me.user.displayName).toBe(demoUsers.multi.displayName);
    expect(me.memberships).toEqual([
      expect.objectContaining({
        companyName: "Atlas Démo SARL",
        roles: ["SalesRep"],
        permissions: ["crm.accounts.read", "crm.accounts.create"],
      }),
      expect.objectContaining({
        companyName: "Oasis Démo SA",
        roles: ["SalesManager"],
        permissions: ["crm.accounts.read", "crm.accounts.create", "connect.sync.run"],
      }),
    ]);
  });

  it("answers every sign-in failure with the same generic 401, also once locked out", async () => {
    const fake = createFakeApi();
    const client = createApiClient({ fetch: fake.fetch });
    const attempt = () =>
      client.login({ userName: demoUsers.rep.email, password: "wrong pass phrase" });
    for (let index = 0; index < 5; index += 1) {
      expect((await failure(attempt())).kind).toBe("invalid-credentials");
    }
    expect((await failure(attempt())).kind).toBe("invalid-credentials");
    // Locked out: even the right pass phrase gets the generic answer.
    const locked = await failure(
      client.login({ userName: demoUsers.rep.email, password: demoPassphrase }),
    );
    expect(locked.kind).toBe("invalid-credentials");
    // Unknown users get the same answers (no account enumeration).
    const unknown = await failure(
      client.login({ userName: "nobody@demo.alias.example", password: "x" }),
    );
    expect(unknown.kind).toBe("invalid-credentials");
  });

  it("requires the antiforgery token on state-changing requests", async () => {
    const { fake } = await signedIn();
    const response = await fake.fetch("/api/v1/auth/logout", { method: "POST" });
    expect(response.status).toBe(400);
    expect(fake.signedInUserId()).toBe(demoUsers.rep.id);
  });

  it("lists only the active company's accounts, sorted, paged and searchable by name or code", async () => {
    const { client } = await signedIn();
    const first = await client.listAccounts({ page: 1, pageSize: 25 });
    expect(first.totalCount).toBe(28);
    expect(first.items).toHaveLength(25);
    expect(first.items[0]?.name).toBe("Anfa Conseil SARL");
    expect((await client.listAccounts({ page: 2, pageSize: 25 })).items).toHaveLength(3);
    expect((await client.listAccounts({ search: "sahara" })).items.map((a) => a.name)).toEqual([
      "Sahara Emballages SA",
    ]);
    expect((await client.listAccounts({ search: "nor-0007" })).items.map((a) => a.code)).toEqual([
      "NOR-0007",
    ]);
    expect(first.items.some((account) => account.name === "Draa Services SARL")).toBe(false);
  });

  it("rejects pageSize 101 with a field error (AT-M1-05)", async () => {
    const { fake } = await signedIn();
    const response = await fake.fetch("/api/v1/crm/accounts?page=1&pageSize=101", {
      headers: { "X-Alias-Company": demoCompanies.atlas.id },
    });
    expect(response.status).toBe(400);
  });

  it("answers 404 for another company's account and 403 for a non-member company (AT-M1-06)", async () => {
    const { client } = await signedIn();
    const oasisAccount = "0190f3a1-0000-7000-8000-0000000005a1";
    expect((await failure(client.getAccount(oasisAccount))).kind).toBe("not-found");
    client.setCompany(demoCompanies.oasis.id);
    expect((await failure(client.listAccounts({}))).kind).toBe("forbidden");
  });

  it("denies create to ReadOnly (AT-M1-07)", async () => {
    const { client } = await signedIn(demoUsers.readOnly.email);
    const error = await failure(
      client.createAccount({ name: "Nouveau compte", countryCode: "MA" }, { idempotencyKey: "k" }),
    );
    expect(error.kind).toBe("forbidden");
  });

  it("creates, replays the same key, refuses a reused key with another body and duplicate codes", async () => {
    const { client, fake } = await signedIn();
    const body = { name: "Nouveau Client SARL", code: "NEW-001", countryCode: "MA" };
    const created = await client.createAccount(body, { idempotencyKey: "key-1" });
    const replay = await client.createAccount(body, { idempotencyKey: "key-1" });
    expect(replay).toEqual(created);
    expect(
      fake.accountsOf(demoCompanies.atlas.id).filter((a) => a.code === "NEW-001"),
    ).toHaveLength(1);
    const reused = await failure(
      client.createAccount({ ...body, name: "Autre" }, { idempotencyKey: "key-1" }),
    );
    expect(reused.kind).toBe("idempotency-key-reused");
    const duplicate = await failure(client.createAccount(body, { idempotencyKey: "key-2" }));
    expect(duplicate.kind).toBe("conflict");
    expect(duplicate.fieldErrors).toEqual([
      { field: "code", messageKey: "crm.accounts.code_duplicate" },
    ]);
  });

  it("validates the §3 rules on the server side too", async () => {
    const { client } = await signedIn();
    const error = await failure(
      client.createAccount({ name: "A", ice: "123", countryCode: "XX" }, { idempotencyKey: "k" }),
    );
    expect(error.kind).toBe("validation");
    expect(error.fieldErrors.map((item) => item.field)).toEqual(["name", "ice", "countryCode"]);
  });

  it("expires the session on request", async () => {
    const { client, fake } = await signedIn();
    fake.expireSession();
    expect((await failure(client.listAccounts({}))).kind).toBe("unauthenticated");
  });
});

// The fake answers like the T03 host (AuthContract.cs `Problems`): slug, top-level messageKey and traceId.
describe("fake CRM API — T03 problem contract", () => {
  const atlas = demoCompanies.atlas.id;
  const oasis = demoCompanies.oasis.id;

  async function raw(
    fake: ReturnType<typeof createFakeApi>,
    method: string,
    path: string,
    headers: Record<string, string> = {},
    body?: unknown,
  ) {
    const response = await fake.fetch(`/api/v1${path}`, {
      method,
      headers: { Accept: "application/json", ...headers },
      ...(body === undefined ? {} : { body: JSON.stringify(body) }),
    });
    const json = (await response.json()) as Record<string, unknown>;
    return { status: response.status, type: json["type"], messageKey: json["messageKey"], json };
  }

  async function signedInFake(email: string = demoUsers.rep.email) {
    const fake = createFakeApi();
    fake.signIn(email);
    const token = (await (await fake.fetch("/api/v1/auth/antiforgery", {})).json()) as {
      requestToken: string;
    };
    return { fake, xsrf: { "X-XSRF-TOKEN": token.requestToken } };
  }

  it("answers a bad sign-in with 401 invalid-credentials (auth.login.failed)", async () => {
    const fake = createFakeApi();
    const answer = await raw(
      fake,
      "POST",
      "/auth/login",
      {},
      {
        userName: demoUsers.rep.email,
        password: "wrong pass phrase",
      },
    );
    expect(answer).toMatchObject({
      status: 401,
      type: "/problems/invalid-credentials",
      messageKey: "auth.login.failed",
    });
    expect(answer.json["traceId"]).toEqual(expect.any(String));
  });

  it.each([
    ["no body", undefined],
    ["no password", { userName: demoUsers.rep.email }],
    ["an empty user name", { userName: " ", password: demoPassphrase }],
    ["a non-text password", { userName: demoUsers.rep.email, password: 12 }],
  ])(
    "answers a sign-in with %s with 400 validation-failed (auth.login.invalid_request)",
    async (_label, body) => {
      const answer = await raw(createFakeApi(), "POST", "/auth/login", {}, body);
      expect(answer).toMatchObject({
        status: 400,
        type: "/problems/validation-failed",
        messageKey: "auth.login.invalid_request",
      });
    },
  );

  it("answers 401 unauthenticated (auth.required) first, even with a malformed company header", async () => {
    const answer = await raw(createFakeApi(), "GET", "/crm/accounts", {
      "X-Alias-Company": "nope",
    });
    expect(answer).toMatchObject({
      status: 401,
      type: "/problems/unauthenticated",
      messageKey: "auth.required",
    });
  });

  it.each([
    ["GET", "/crm/accounts"],
    ["GET", "/crm/accounts/0190f3a1-0000-7000-8000-000000000001"],
    ["POST", "/crm/accounts"],
    ["GET", "/auth/me"],
  ])(
    "answers a malformed company header on %s %s with 400 company-header-invalid",
    async (method, path) => {
      const { fake, xsrf } = await signedInFake();
      for (const value of [
        "not-a-guid",
        "00000000-0000-0000-0000-000000000000",
        `${atlas},${atlas}`,
      ]) {
        const answer = await raw(
          fake,
          method,
          path,
          { ...xsrf, "X-Alias-Company": value },
          method === "POST" ? { name: "Test SARL", countryCode: "MA" } : undefined,
        );
        expect(answer).toMatchObject({
          status: 400,
          type: "/problems/company-header-invalid",
          messageKey: "company.header_invalid",
        });
      }
    },
  );

  it("checks the company header before the antiforgery token (T03 order)", async () => {
    const { fake } = await signedInFake();
    const malformed = await raw(fake, "POST", "/crm/accounts", { "X-Alias-Company": "x" }, {});
    expect(malformed.type).toBe("/problems/company-header-invalid");
    const foreign = await raw(fake, "POST", "/crm/accounts", { "X-Alias-Company": oasis }, {});
    expect(foreign).toMatchObject({ status: 403, messageKey: "company.access_denied" });
    const allowed = await raw(fake, "POST", "/crm/accounts", { "X-Alias-Company": atlas }, {});
    expect(allowed).toMatchObject({
      status: 400,
      type: "/problems/antiforgery-invalid",
      messageKey: "auth.antiforgery_invalid",
    });
  });

  it("answers a non-member company with 403 forbidden (company.access_denied) on every path", async () => {
    const { fake } = await signedInFake();
    for (const path of ["/crm/accounts", "/auth/me"]) {
      const answer = await raw(fake, "GET", path, { "X-Alias-Company": oasis });
      expect(answer).toMatchObject({
        status: 403,
        type: "/problems/forbidden",
        messageKey: "company.access_denied",
      });
    }
  });

  it("answers a permission endpoint without company or permission with 403 forbidden (auth.forbidden), before antiforgery", async () => {
    const { fake } = await signedInFake(demoUsers.readOnly.email);
    const noCompany = await raw(fake, "GET", "/crm/accounts");
    expect(noCompany).toMatchObject({
      status: 403,
      type: "/problems/forbidden",
      messageKey: "auth.forbidden",
    });
    const noPermission = await raw(fake, "POST", "/crm/accounts", { "X-Alias-Company": atlas }, {});
    expect(noPermission).toMatchObject({ status: 403, messageKey: "auth.forbidden" });
  });

  // Review round 4 N-2: once the header is a valid GUID of a membership, the same company is used
  // everywhere, whatever the letter case of the header.
  it("treats the company header case-insensitively everywhere (list, detail, create, duplicates, replay)", async () => {
    const { fake, xsrf } = await signedInFake();
    const lower = { ...xsrf, "X-Alias-Company": atlas.toLowerCase() };
    const upper = { ...xsrf, "X-Alias-Company": atlas.toUpperCase() };
    const listLower = await raw(fake, "GET", "/crm/accounts?pageSize=100", lower);
    const listUpper = await raw(fake, "GET", "/crm/accounts?pageSize=100", upper);
    expect(listUpper.status).toBe(200);
    expect(listUpper.json["totalCount"]).toBe(listLower.json["totalCount"]);
    expect(listUpper.json["totalCount"]).toBeGreaterThan(0);
    const first = (listLower.json["items"] as { id: string; code: string | null }[])[0];
    const detail = await raw(fake, "GET", `/crm/accounts/${first?.id ?? ""}`, upper);
    expect(detail.status).toBe(200);
    const created = await raw(
      fake,
      "POST",
      "/crm/accounts",
      { ...upper, "Idempotency-Key": "k-case" },
      { name: "Casse SARL", code: "CAS-0001", countryCode: "MA" },
    );
    expect(created.status).toBe(201);
    const replay = await fake.fetch("/api/v1/crm/accounts", {
      method: "POST",
      headers: { Accept: "application/json", ...lower, "Idempotency-Key": "k-case" },
      body: JSON.stringify({ name: "Casse SARL", code: "CAS-0001", countryCode: "MA" }),
    });
    expect(replay.status).toBe(201);
    // The host marks a replay with no header.
    expect(replay.headers.has("Idempotent-Replayed")).toBe(false);
    expect(await replay.json()).toMatchObject({ id: created.json["id"] });
    const duplicate = await raw(
      fake,
      "POST",
      "/crm/accounts",
      { ...lower, "Idempotency-Key": "k-case-2" },
      { name: "Autre SARL", code: "CAS-0001", countryCode: "MA" },
    );
    expect(duplicate).toMatchObject({ status: 409, type: "/problems/duplicate-code" });
    const listAfter = await raw(fake, "GET", "/crm/accounts?pageSize=100", lower);
    expect(listAfter.json["totalCount"]).toBe(Number(listLower.json["totalCount"]) + 1);
  });

  // T09c: requests compared with the real host.
  it("refuses a code that differs only by case (D-40), and keeps no refused answer for its key", async () => {
    const { fake, xsrf } = await signedInFake();
    const create = (key: string, code: string) =>
      raw(
        fake,
        "POST",
        "/crm/accounts",
        { ...xsrf, "X-Alias-Company": atlas, "Idempotency-Key": key },
        { name: "Casse SARL", code },
      );
    expect(await create("k-1", "sah-0142")).toMatchObject({
      status: 409,
      type: "/problems/duplicate-code",
    });
    const created = await create("k-1", "sah-9999");
    expect(created.status).toBe(201);
    expect(created.json["createdAt"]).toMatch(/^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{6}\+00:00$/);
  });

  it.each([
    ["", 400],
    ["cle avec espace", 400],
    ["k".repeat(201), 400],
    ["k".repeat(200), 201],
    ["not-a-uuid", 201],
  ])("answers the Idempotency-Key %j with %i", async (key, status) => {
    const { fake, xsrf } = await signedInFake();
    const answer = await raw(
      fake,
      "POST",
      "/crm/accounts",
      { ...xsrf, "X-Alias-Company": atlas, "Idempotency-Key": key },
      { name: "Clé SARL" },
    );
    expect(answer.status).toBe(status);
    if (status === 400) {
      expect(answer.json["errors"]).toEqual([
        { field: "Idempotency-Key", messageKey: "validation.idempotency_key" },
      ]);
    }
  });

  it.each([
    ["page=2147483648", "page", "validation.page"],
    ["page=1.0", "page", "validation.page"],
    ["page=1&page=2", "page", "validation.page"],
    ["pageSize=101", "pageSize", "validation.page_size"],
    [`search=${"x".repeat(101)}`, "search", "validation.max_length"],
  ])("refuses the list parameter %s", async (query, field, messageKey) => {
    const { fake, xsrf } = await signedInFake();
    const answer = await raw(fake, "GET", `/crm/accounts?${query}`, {
      ...xsrf,
      "X-Alias-Company": atlas,
    });
    expect(answer.status).toBe(400);
    expect(answer.json["errors"]).toEqual([
      { field, messageKey, ...(field === "search" ? { params: { max: 100 } } : {}) },
    ]);
  });

  it("answers the last page number and 100 characters of search with an empty list", async () => {
    const { fake, xsrf } = await signedInFake();
    for (const query of ["page=2147483647", `search=${"x".repeat(100)}`]) {
      const answer = await raw(fake, "GET", `/crm/accounts?${query}`, {
        ...xsrf,
        "X-Alias-Company": atlas,
      });
      expect(answer).toMatchObject({ status: 200, json: { items: [] } });
    }
  });

  it("answers an account id that is not a GUID with 403: it is no route of the host", async () => {
    const { fake, xsrf } = await signedInFake();
    const headers = { ...xsrf, "X-Alias-Company": atlas };
    expect((await raw(fake, "GET", "/crm/accounts/not-an-id", headers)).status).toBe(403);
    const unknown = "/crm/accounts/0190f3a1-0000-7000-8000-00000000ffff";
    expect((await raw(fake, "GET", unknown, headers)).status).toBe(404);
  });

  // Review round 5 L-1 (lead): the T03 host has a deny-all FallbackPolicy, applied before antiforgery to
  // any request without an endpoint of its own (unknown route, or a known path with another method):
  // 401 signed out, 403 /problems/forbidden signed in. Never 404 or 405.
  it("answers an unknown route or method with 401 when signed out (deny-all fallback policy)", async () => {
    const fake = createFakeApi();
    const answers = [
      await raw(fake, "DELETE", "/crm/accounts"),
      await raw(fake, "GET", "/auth/logout"),
      await raw(fake, "GET", "/auth/login"),
      await raw(fake, "GET", "/crm/unknown"),
      await raw(fake, "POST", "/crm/unknown"),
      await raw(fake, "PATCH", "/unknown"),
    ];
    for (const answer of answers) {
      expect(answer).toMatchObject({
        status: 401,
        type: "/problems/unauthenticated",
        messageKey: "auth.required",
      });
      expect(answer.json["traceId"]).toEqual(expect.any(String));
    }
  });

  it("answers an unknown route or method with 403 forbidden when signed in, before antiforgery", async () => {
    const { fake, xsrf } = await signedInFake();
    const company = { ...xsrf, "X-Alias-Company": atlas };
    const answers = [
      await raw(fake, "DELETE", "/crm/accounts", company),
      await raw(fake, "PUT", "/crm/accounts/0190f3a1-0000-7000-8000-0000000005a1", company),
      await raw(fake, "POST", "/auth/me", xsrf),
      await raw(fake, "GET", "/auth/logout"),
      await raw(fake, "GET", "/auth/login"),
      await raw(fake, "DELETE", "/auth/antiforgery", xsrf),
      await raw(fake, "GET", "/crm/unknown", company),
      await raw(fake, "GET", "/unknown"),
      // No antiforgery token: the fallback policy answers first (D6: not 400 antiforgery-invalid).
      await raw(fake, "POST", "/crm/unknown", { "X-Alias-Company": atlas }),
      await raw(fake, "DELETE", "/crm/accounts"),
    ];
    for (const answer of answers) {
      expect(answer).toMatchObject({
        status: 403,
        type: "/problems/forbidden",
        messageKey: "auth.forbidden",
      });
      expect(answer.json["traceId"]).toEqual(expect.any(String));
    }
    const response = await fake.fetch("/api/v1/crm/accounts", {
      method: "DELETE",
      headers: company,
    });
    expect(response.headers.get("Allow")).toBeNull();
  });

  it("checks the company header before the fallback policy", async () => {
    const { fake, xsrf } = await signedInFake();
    expect(
      await raw(fake, "DELETE", "/crm/unknown", { ...xsrf, "X-Alias-Company": "not-a-guid" }),
    ).toMatchObject({ status: 400, type: "/problems/company-header-invalid" });
    expect(
      await raw(fake, "DELETE", "/crm/unknown", { ...xsrf, "X-Alias-Company": oasis }),
    ).toMatchObject({
      status: 403,
      type: "/problems/forbidden",
      messageKey: "company.access_denied",
    });
  });

  it("sends a top-level messageKey and traceId on every problem it produces", async () => {
    const { fake, xsrf } = await signedInFake();
    const company = { ...xsrf, "X-Alias-Company": atlas };
    const created = await raw(
      fake,
      "POST",
      "/crm/accounts",
      { ...company, "Idempotency-Key": "k-1" },
      { name: "Clé SARL", code: "SAH-0142", countryCode: "MA" },
    );
    const accepted = await raw(
      fake,
      "POST",
      "/crm/accounts",
      { ...company, "Idempotency-Key": "k-1" },
      { name: "Clé SARL" },
    );
    expect(accepted.status).toBe(201);
    const answers = [
      created,
      await raw(
        fake,
        "POST",
        "/crm/accounts",
        { ...company, "Idempotency-Key": "k-1" },
        { name: "Autre SARL", countryCode: "MA" },
      ),
      await raw(fake, "POST", "/crm/accounts", company, { name: "A", countryCode: "MA" }),
      await raw(fake, "GET", "/crm/accounts?pageSize=101", company),
      await raw(fake, "GET", "/crm/accounts/0190f3a1-0000-7000-8000-0000000005a1", company),
      await raw(fake, "GET", "/crm/unknown", company),
    ];
    expect(answers.map((answer) => [answer.status, answer.type, answer.messageKey])).toEqual([
      [409, "/problems/duplicate-code", "crm.accounts.code_duplicate"],
      [422, "/problems/idempotency-key-reused", "idempotency.key_reused"],
      [400, "/problems/validation-failed", "validation.failed"],
      [400, "/problems/validation-failed", "validation.failed"],
      [404, "/problems/not-found", "resource.not_found"],
      [403, "/problems/forbidden", "auth.forbidden"],
    ]);
    for (const answer of answers) {
      expect(answer.messageKey).toMatch(/^[a-z_]+(\.[a-z_]+)+$/);
      expect(answer.json["traceId"]).toEqual(expect.any(String));
    }
  });
});
