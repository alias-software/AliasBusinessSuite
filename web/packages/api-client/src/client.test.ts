// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from "vitest";
import { apiPath, createApiClient, type FetchLike } from "./client";
import { problemTypeName, problemTypes } from "./contract";
import { ApiError, isApiError, problemSlug } from "./errors";
import { createIdempotentAttempt } from "./idempotency";

interface Call {
  readonly url: string;
  readonly init: RequestInit;
  readonly headers: Headers;
}

const json = (status: number, body: unknown, headers: Record<string, string> = {}) =>
  new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json", ...headers },
  });
const problem = (status: number, body: unknown, headers: Record<string, string> = {}) =>
  new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/problem+json", ...headers },
  });
const noContent = () => new Response(null, { status: 204 });

/** A transport that answers with the given responses in order and records every call. */
function scripted(...answers: (Response | Error | DOMException | (() => Response))[]) {
  const calls: Call[] = [];
  const fetch: FetchLike = (url, init) => {
    calls.push({ url, init, headers: new Headers(init.headers) });
    const answer = answers.shift();
    if (answer === undefined) return Promise.reject(new Error(`unexpected request ${url}`));
    if (answer instanceof Response) return Promise.resolve(answer);
    if (typeof answer === "function") return Promise.resolve(answer());
    return Promise.reject(answer);
  };
  return { fetch, calls };
}

const account = {
  id: "0190f3a1-0000-7000-8000-000000000001",
  name: "Sahara Emballages SA",
  code: "SAH-0142",
  ice: "000000000000001",
  email: null,
  phone: null,
  city: "Casablanca",
  countryCode: "MA",
  source: "manual",
  createdAt: "2026-11-01T09:15:00Z",
  updatedAt: "2026-11-01T09:15:00Z",
};
const token = { headerName: "X-XSRF-TOKEN", requestToken: "af-1" };
const companyA = "0190f3a0-0000-7000-8000-00000000a71a";
const body = { name: "Sahara Emballages SA", countryCode: "MA" };

async function caught(promise: Promise<unknown>): Promise<ApiError> {
  try {
    await promise;
  } catch (error) {
    if (isApiError(error)) return error;
    throw error;
  }
  throw new Error("expected the request to fail");
}

afterEach(() => {
  vi.restoreAllMocks();
});

describe("apiPath", () => {
  it("prefixes the versioned base path", () => {
    expect(apiPath("/crm/accounts")).toBe("/api/v1/crm/accounts");
  });

  it.each(["accounts", "//evil.example/x", "/\\evil.example", "https://evil.example/x"])(
    "rejects %s, which could address another origin",
    (path) => {
      expect(() => apiPath(path)).toThrow();
    },
  );
});

describe("transport", () => {
  it("sends same-origin cookies, asks for JSON, never caches and does not follow redirects", async () => {
    const { fetch, calls } = scripted(json(200, { user: {}, memberships: [] }));
    const client = createApiClient({ fetch });
    await caught(client.me());
    const [call] = calls;
    expect(call?.url).toBe("/api/v1/auth/me");
    expect(call?.init.credentials).toBe("same-origin");
    expect(call?.init.cache).toBe("no-store");
    expect(call?.init.redirect).toBe("manual");
    expect(call?.headers.get("Accept")).toBe("application/json");
  });

  it("does not send the company header on /auth requests", async () => {
    const { fetch, calls } = scripted(
      json(200, { user: { id: "u", userName: "u@x", displayName: "U" }, memberships: [] }),
    );
    const client = createApiClient({ fetch });
    client.setCompany(companyA);
    await client.me();
    expect(calls[0]?.headers.has("X-Alias-Company")).toBe(false);
  });

  it("sends X-Alias-Company from the active company on CRM requests", async () => {
    const { fetch, calls } = scripted(json(200, account), json(200, account));
    const client = createApiClient({ fetch });
    client.setCompany(companyA);
    await client.getAccount(account.id);
    client.setCompany("0190f3a0-0000-7000-8000-0000000005a5");
    await client.getAccount(account.id);
    expect(calls.map((call) => call.headers.get("X-Alias-Company"))).toEqual([
      companyA,
      "0190f3a0-0000-7000-8000-0000000005a5",
    ]);
  });

  it("refuses a company-scoped request without an active company", async () => {
    const { fetch, calls } = scripted();
    const client = createApiClient({ fetch });
    await expect(client.listAccounts({})).rejects.toThrow(/No active company/);
    expect(calls).toHaveLength(0);
  });

  it("builds the list query: trimmed search, 1-based page, page size capped at 100", async () => {
    const page = { items: [account], page: 2, pageSize: 100, totalCount: 101 };
    const { fetch, calls } = scripted(json(200, page), json(200, page), json(200, page));
    const client = createApiClient({ fetch });
    client.setCompany(companyA);
    await client.listAccounts({ search: "  sahara ", page: 2, pageSize: 500 });
    await client.listAccounts({ search: "   " });
    await client.listAccounts({ page: 0, pageSize: 0 });
    expect(calls.map((call) => call.url)).toEqual([
      "/api/v1/crm/accounts?search=sahara&page=2&pageSize=100",
      "/api/v1/crm/accounts?page=1&pageSize=25",
      "/api/v1/crm/accounts?page=1&pageSize=1",
    ]);
  });

  it("encodes the account id in the path", async () => {
    const { fetch, calls } = scripted(json(404, {}));
    const client = createApiClient({ fetch });
    client.setCompany(companyA);
    await caught(client.getAccount("a/b?c"));
    expect(calls[0]?.url).toBe("/api/v1/crm/accounts/a%2Fb%3Fc");
  });

  // The document is the truth (lead decision 2026-12-29): a member that the server stops sending is a broken contract,
  // not an empty value.
  it.each(Object.keys(account))("rejects an account without its member %s", async (member) => {
    const sparse = Object.fromEntries(Object.entries(account).filter(([key]) => key !== member));
    const page = { items: [account, sparse], page: 1, pageSize: 25, totalCount: 2 };
    const { fetch } = scripted(json(200, sparse), json(200, page));
    const client = createApiClient({ fetch });
    client.setCompany(companyA);
    expect((await caught(client.getAccount(account.id))).kind).toBe("invalid-response");
    expect((await caught(client.listAccounts({}))).kind).toBe("invalid-response");
  });

  it("accepts null only where the document allows it", async () => {
    const nullable = ["code", "ice", "email", "phone", "city"];
    for (const member of Object.keys(account)) {
      const { fetch } = scripted(json(200, { ...account, [member]: null }));
      const client = createApiClient({ fetch });
      client.setCompany(companyA);
      const answer = client.getAccount(account.id);
      if (nullable.includes(member)) expect(await answer).toHaveProperty(member, null);
      else expect((await caught(answer)).kind).toBe("invalid-response");
    }
  });

  it("rejects a user of /auth/me without its name, and a membership without its permissions", async () => {
    const user = { id: "u", userName: "a@b.ma", displayName: "A" };
    const membership = { companyId: companyA, companyName: "A", roles: [] };
    const { fetch } = scripted(
      json(200, { user: { ...user, userName: null }, memberships: [] }),
      json(200, { user, memberships: [membership] }),
      json(200, { user, memberships: [{ ...membership, permissions: [] }] }),
    );
    const client = createApiClient({ fetch });
    expect((await caught(client.me())).kind).toBe("invalid-response");
    expect((await caught(client.me())).kind).toBe("invalid-response");
    expect((await client.me()).user.userName).toBe("a@b.ma");
  });
});

describe("antiforgery (ADR-0005)", () => {
  it("fetches the token once and sends it on every state-changing request", async () => {
    const { fetch, calls } = scripted(json(200, token), json(201, account), json(201, account));
    const client = createApiClient({ fetch });
    client.setCompany(companyA);
    await client.createAccount(body, { idempotencyKey: "k1" });
    await client.createAccount({ ...body, name: "Autre" }, { idempotencyKey: "k2" });
    expect(calls.map((call) => `${call.init.method ?? ""} ${call.url}`)).toEqual([
      "GET /api/v1/auth/antiforgery",
      "POST /api/v1/crm/accounts",
      "POST /api/v1/crm/accounts",
    ]);
    expect(calls[1]?.headers.get("X-XSRF-TOKEN")).toBe("af-1");
    expect(calls[2]?.headers.get("X-XSRF-TOKEN")).toBe("af-1");
    expect(calls[0]?.headers.has("X-XSRF-TOKEN")).toBe(false);
  });

  it("uses the header name sent by the server", async () => {
    const { fetch, calls } = scripted(
      json(200, { headerName: "RequestVerificationToken", requestToken: "t" }),
      noContent(),
    );
    await createApiClient({ fetch }).logout();
    expect(calls[1]?.headers.get("RequestVerificationToken")).toBe("t");
  });

  it("rejects a token response without the header name, which the document requires", async () => {
    const { fetch } = scripted(json(200, { requestToken: "t" }));
    expect((await caught(createApiClient({ fetch }).logout())).kind).toBe("invalid-response");
  });

  it("rejects a header name that is not an HTTP token", async () => {
    const { fetch } = scripted(json(200, { headerName: "X: evil", requestToken: "t" }));
    expect((await caught(createApiClient({ fetch }).logout())).kind).toBe("invalid-response");
  });

  it("does not send a token with the sign-in request and fetches a new one after sign-in", async () => {
    const { fetch, calls } = scripted(
      json(200, token),
      noContent(),
      noContent(),
      json(200, { ...token, requestToken: "af-2" }),
      noContent(),
    );
    const client = createApiClient({ fetch });
    await client.logout();
    await client.login({ userName: "a@b.c", password: "p" });
    await client.logout();
    expect(calls[2]?.url).toBe("/api/v1/auth/login");
    expect(calls[2]?.headers.has("X-XSRF-TOKEN")).toBe(false);
    expect(calls[3]?.url).toBe("/api/v1/auth/antiforgery");
    expect(calls[4]?.headers.get("X-XSRF-TOKEN")).toBe("af-2");
  });

  it("fetches a new token and retries once when the token is rejected", async () => {
    const rejected = () => problem(400, { type: "/problems/antiforgery-invalid", status: 400 });
    const { fetch, calls } = scripted(
      json(200, token),
      rejected,
      json(200, { ...token, requestToken: "af-2" }),
      json(201, account),
    );
    const client = createApiClient({ fetch });
    client.setCompany(companyA);
    await client.createAccount(body, { idempotencyKey: "k1" });
    expect(calls.map((call) => call.headers.get("X-XSRF-TOKEN"))).toEqual([
      null,
      "af-1",
      null,
      "af-2",
    ]);
    // The retry is the same attempt: same idempotency key.
    expect(calls[1]?.headers.get("Idempotency-Key")).toBe("k1");
    expect(calls[3]?.headers.get("Idempotency-Key")).toBe("k1");
  });

  it("gives up after the second rejection", async () => {
    const rejected = () => problem(400, { type: "/problems/antiforgery-invalid", status: 400 });
    const { fetch, calls } = scripted(json(200, token), rejected, json(200, token), rejected);
    const client = createApiClient({ fetch });
    expect((await caught(client.logout())).kind).toBe("antiforgery");
    expect(calls).toHaveLength(4);
  });
});

describe("the session belongs to the user on screen (SEC G2-4)", () => {
  const userA = "0190f3a0-0000-7000-8000-000000000001";
  const userB = "0190f3a0-0000-7000-8000-000000000002";
  const meOf = (id: string, companies: readonly string[] = [companyA]) =>
    json(200, {
      user: { id, userName: "a@b.ma", displayName: "A" },
      memberships: companies.map((companyId) => ({
        companyId,
        companyName: "A",
        roles: [],
        permissions: [],
      })),
    });
  const rejected = () => problem(400, { type: "/problems/antiforgery-invalid", status: 400 });
  const create = "/api/v1/crm/accounts";

  function onScreen(...answers: Parameters<typeof scripted>) {
    const onIdentityChanged = vi.fn();
    const { fetch, calls } = scripted(...answers);
    const client = createApiClient({ fetch, onIdentityChanged });
    client.setUser(userA);
    client.setCompany(companyA);
    const write = () => client.createAccount(body, { idempotencyKey: "k1" });
    const urls = () => calls.map((call) => call.url);
    return { client, write, calls, urls, onIdentityChanged };
  }

  it("asks /auth/me after a rejected token, and repeats the request for the same user", async () => {
    const { write, urls, calls, onIdentityChanged } = onScreen(
      json(200, token),
      meOf(userA),
      rejected,
      json(200, { ...token, requestToken: "af-2" }),
      meOf(userA),
      json(201, account),
    );
    await write();
    expect(urls()).toEqual([
      "/api/v1/auth/antiforgery",
      "/api/v1/auth/me",
      create,
      "/api/v1/auth/antiforgery",
      "/api/v1/auth/me",
      create,
    ]);
    expect(calls[5]?.headers.get("X-XSRF-TOKEN")).toBe("af-2");
    expect(calls[5]?.headers.get("Idempotency-Key")).toBe("k1");
    expect(onIdentityChanged).not.toHaveBeenCalled();
  });

  it("does not repeat a rejected request once another user is signed in", async () => {
    const { write, urls, onIdentityChanged } = onScreen(
      json(200, token),
      meOf(userA),
      rejected,
      json(200, { ...token, requestToken: "af-b" }),
      meOf(userB),
    );
    expect((await caught(write())).kind).toBe("identity-changed");
    expect(urls().filter((url) => url === create)).toHaveLength(1);
    expect(onIdentityChanged).toHaveBeenCalledTimes(1);
    expect(onIdentityChanged).toHaveBeenCalledWith(
      expect.objectContaining({ user: expect.objectContaining({ id: userB }) as unknown }),
    );
  });

  it("does not send the first write of a tab after another user signed in: no token was rejected yet", async () => {
    const { write, urls, onIdentityChanged } = onScreen(json(200, token), meOf(userB));
    expect((await caught(write())).kind).toBe("identity-changed");
    expect(urls()).not.toContain(create);
    expect(onIdentityChanged).toHaveBeenCalledTimes(1);
  });

  it("does not sign another user out", async () => {
    const { client, urls } = onScreen(json(200, token), meOf(userB));
    expect((await caught(client.logout())).kind).toBe("identity-changed");
    expect(urls()).not.toContain("/api/v1/auth/logout");
  });

  it("tells two writes at the same time once", async () => {
    const { write, urls, onIdentityChanged } = onScreen(json(200, token), meOf(userB));
    const errors = await Promise.all([caught(write()), caught(write())]);
    expect(errors.map((error) => error.kind)).toEqual(["identity-changed", "identity-changed"]);
    expect(urls()).toHaveLength(2);
    expect(onIdentityChanged).toHaveBeenCalledTimes(1);
  });

  it("does not write when the user lost the active company, but still signs out", async () => {
    const { client, write, urls, onIdentityChanged } = onScreen(
      json(200, token),
      meOf(userA, []),
      noContent(),
    );
    expect((await caught(write())).kind).toBe("identity-changed");
    expect(onIdentityChanged).toHaveBeenCalledTimes(1);
    await client.logout();
    expect(urls()).toEqual(["/api/v1/auth/antiforgery", "/api/v1/auth/me", "/api/v1/auth/logout"]);
  });

  it("asks once per token, not at every write, and again for another user on screen", async () => {
    const { client, write, urls } = onScreen(
      json(200, token),
      meOf(userA),
      json(201, account),
      json(201, account),
      json(200, token),
      meOf(userB),
      json(201, account),
    );
    await write();
    await write();
    client.setUser(userA);
    expect(urls().filter((url) => url === "/api/v1/auth/me")).toHaveLength(1);
    client.setUser(userB);
    await write();
    expect(urls().filter((url) => url === "/api/v1/auth/me")).toHaveLength(2);
  });

  it("does not write when the check itself fails, and tries again the next time", async () => {
    const { write, urls, onIdentityChanged } = onScreen(
      json(200, token),
      new TypeError("Failed to fetch"),
      json(200, token),
      meOf(userA),
      json(201, account),
    );
    expect((await caught(write())).kind).toBe("network");
    expect(urls()).not.toContain(create);
    await write();
    expect(urls().at(-1)).toBe(create);
    expect(onIdentityChanged).not.toHaveBeenCalled();
  });
});

describe("antiforgery header name (review S4)", () => {
  it.each([
    "X-Alias-Company",
    "x-alias-company",
    "Idempotency-Key",
    "IDEMPOTENCY-KEY",
    "content-type",
  ])("falls back to X-XSRF-TOKEN when the server names %s", async (headerName) => {
    const { fetch, calls } = scripted(
      json(200, { headerName, requestToken: "af-1" }),
      json(201, account),
    );
    const client = createApiClient({ fetch });
    client.setCompany(companyA);
    await client.createAccount(body, { idempotencyKey: "k1" });
    const post = calls[1];
    expect(post?.headers.get("X-XSRF-TOKEN")).toBe("af-1");
    expect(post?.headers.get("X-Alias-Company")).toBe(companyA);
    expect(post?.headers.get("Idempotency-Key")).toBe("k1");
    expect(post?.headers.get("Content-Type")).toBe("application/json");
  });

  it("uses another valid header name as sent", async () => {
    const { fetch, calls } = scripted(
      json(200, { headerName: "X-CSRF-Custom", requestToken: "af-1" }),
      noContent(),
    );
    await createApiClient({ fetch }).logout();
    expect(calls[1]?.headers.get("X-CSRF-Custom")).toBe("af-1");
  });
});

describe("Accept header (review item 8)", () => {
  it("sends Accept: application/json on every request", async () => {
    const me = {
      user: { id: "u", userName: "a@b.ma", displayName: "A" },
      memberships: [],
    };
    const page = { items: [], page: 1, pageSize: 25, totalCount: 0 };
    const { fetch, calls } = scripted(
      noContent(),
      json(200, me),
      json(200, page),
      json(200, account),
      json(200, token),
      json(201, account),
      noContent(),
    );
    const client = createApiClient({ fetch });
    client.setCompany(companyA);
    await client.login({ userName: "a@b.ma", password: "p" });
    await client.me();
    await client.listAccounts({});
    await client.getAccount(account.id);
    await client.createAccount(body, { idempotencyKey: "k1" });
    await client.logout();
    expect(calls).toHaveLength(7);
    for (const call of calls) expect(call.headers.get("Accept")).toBe("application/json");
  });
});

describe("antiforgery retry only on the antiforgery-invalid slug (T03 contract)", () => {
  // Every other 400 a state-changing request can get from the T03 host or the framework.
  const other400s: [string, () => Response][] = [
    [
      "ASP.NET's generic RFC 9110 type",
      () =>
        problem(400, {
          type: "https://tools.ietf.org/html/rfc9110#section-15.5.1",
          title: "Bad Request",
          status: 400,
        }),
    ],
    ["no type", () => problem(400, { status: 400 })],
    [
      "bad-request",
      () => problem(400, { type: "/problems/bad-request", messageKey: "error.bad_request" }),
    ],
    [
      "company-header-invalid",
      () =>
        problem(400, {
          type: "/problems/company-header-invalid",
          messageKey: "company.header_invalid",
        }),
    ],
    [
      "validation-failed",
      () =>
        problem(400, {
          type: "/problems/validation-failed",
          errors: [{ field: "name", messageKey: "validation.required" }],
        }),
    ],
    ["an unknown slug", () => problem(400, { type: "/problems/something-new" })],
  ];

  it.each(other400s)("does not retry a 400 with %s on a POST", async (_label, answer) => {
    const { fetch, calls } = scripted(json(200, token), answer);
    const client = createApiClient({ fetch });
    client.setCompany(companyA);
    const error = await caught(client.createAccount(body, { idempotencyKey: "k1" }));
    expect(error.kind).toBe("validation");
    expect(error.status).toBe(400);
    expect(calls.map((call) => call.url)).toEqual([
      "/api/v1/auth/antiforgery",
      "/api/v1/crm/accounts",
    ]);
  });

  it("keeps the cached token after another 400 (no refetch on the next request)", async () => {
    const { fetch, calls } = scripted(
      json(200, token),
      problem(400, { type: "/problems/bad-request" }),
      json(201, account),
    );
    const client = createApiClient({ fetch });
    client.setCompany(companyA);
    await caught(client.createAccount(body, { idempotencyKey: "k1" }));
    await client.createAccount(body, { idempotencyKey: "k1" });
    expect(calls.map((call) => call.url)).toEqual([
      "/api/v1/auth/antiforgery",
      "/api/v1/crm/accounts",
      "/api/v1/crm/accounts",
    ]);
  });

  it("returns a second antiforgery-invalid to the caller, without a second retry", async () => {
    const rejected = () =>
      problem(400, {
        type: "/problems/antiforgery-invalid",
        messageKey: "auth.antiforgery_invalid",
      });
    const { fetch, calls } = scripted(json(200, token), rejected, json(200, token), rejected);
    const client = createApiClient({ fetch });
    client.setCompany(companyA);
    const error = await caught(client.createAccount(body, { idempotencyKey: "k1" }));
    expect(error.kind).toBe("antiforgery");
    expect(error.problemType).toBe("antiforgery-invalid");
    expect(calls).toHaveLength(4);
  });

  it("does not retry a 400 on login (review L2c)", async () => {
    const { fetch, calls } = scripted(
      problem(400, {
        type: "/problems/validation-failed",
        messageKey: "auth.login.invalid_request",
      }),
    );
    const error = await caught(
      createApiClient({ fetch }).login({ userName: "a@b.ma", password: "p" }),
    );
    expect(error.kind).toBe("validation");
    expect(calls.map((call) => call.url)).toEqual(["/api/v1/auth/login"]);
  });

  it("does not retry a 400 on a GET", async () => {
    const { fetch, calls } = scripted(problem(400, { type: "/problems/company-header-invalid" }));
    const client = createApiClient({ fetch });
    client.setCompany(companyA);
    expect((await caught(client.listAccounts({}))).kind).toBe("validation");
    expect(calls).toHaveLength(1);
  });

  // Review round 4 N-1: refresh + retry only where a token was sent (state-changing, not sign-in).
  const antiforgeryRejected = () =>
    problem(400, { type: "/problems/antiforgery-invalid", messageKey: "auth.antiforgery_invalid" });

  it("does not refresh or retry when the sign-in request gets antiforgery-invalid (N-1)", async () => {
    const { fetch, calls } = scripted(antiforgeryRejected());
    const error = await caught(
      createApiClient({ fetch }).login({ userName: "a@b.ma", password: "p" }),
    );
    expect(error.kind).toBe("antiforgery");
    expect(calls.map((call) => call.url)).toEqual(["/api/v1/auth/login"]);
  });

  it("does not refresh or retry when a GET gets antiforgery-invalid (N-1)", async () => {
    const { fetch, calls } = scripted(antiforgeryRejected());
    const client = createApiClient({ fetch });
    client.setCompany(companyA);
    expect((await caught(client.listAccounts({}))).kind).toBe("antiforgery");
    expect(calls.map((call) => call.url)).toEqual(["/api/v1/crm/accounts?page=1&pageSize=25"]);
  });

  it("still refreshes and retries sign-out (state-changing, not sign-in) once (N-1)", async () => {
    const { fetch, calls } = scripted(
      json(200, token),
      antiforgeryRejected(),
      json(200, { ...token, requestToken: "af-2" }),
      noContent(),
    );
    await createApiClient({ fetch }).logout();
    expect(calls.map((call) => call.url)).toEqual([
      "/api/v1/auth/antiforgery",
      "/api/v1/auth/logout",
      "/api/v1/auth/antiforgery",
      "/api/v1/auth/logout",
    ]);
    expect(calls[3]?.headers.get("X-XSRF-TOKEN")).toBe("af-2");
  });
});

describe("problem type slugs (T03 host and framework problems)", () => {
  it.each([
    [401, "invalid-credentials", "invalidCredentials"],
    [400, "validation-failed", "validation"],
    [415, "unsupported-media-type", "unsupportedMediaType"],
    [401, "unauthenticated", "unauthenticated"],
    [403, "forbidden", "forbidden"],
    [400, "company-header-invalid", "companyHeaderInvalid"],
    [400, "antiforgery-invalid", "antiforgery"],
    [429, "rate-limited", "rateLimited"],
    [404, "not-found", "notFound"],
    [400, "bad-request", "badRequest"],
    [405, "method-not-allowed", "methodNotAllowed"],
    [409, "conflict", "conflict"],
    [500, "internal-error", "internalError"],
  ] as const)("knows %i %s", (_status, slug, name) => {
    expect(problemTypes[name]).toBe(slug);
    expect(problemTypeName(slug)).toBe(name);
    expect(problemTypeName(problemSlug(`/problems/${slug}`))).toBe(name);
  });

  it("has no name for an unknown or missing slug", () => {
    expect(problemTypeName("something-new")).toBeUndefined();
    expect(problemTypeName(undefined)).toBeUndefined();
    expect(problemTypeName("toString")).toBeUndefined();
  });
});

describe("support reference (review F2)", () => {
  it("uses traceId, else correlationId", async () => {
    const { fetch } = scripted(
      problem(500, { status: 500, correlationId: "corr-9" }),
      problem(500, { status: 500, traceId: "00-t", correlationId: "corr-9" }),
    );
    const client = createApiClient({ fetch });
    client.setCompany(companyA);
    expect((await caught(client.listAccounts({}))).traceId).toBe("corr-9");
    expect((await caught(client.listAccounts({}))).traceId).toBe("00-t");
  });
});

describe("problem details → typed errors (ADR-0008)", () => {
  const client = (fetch: FetchLike) => {
    const instance = createApiClient({ fetch });
    instance.setCompany(companyA);
    return instance;
  };

  it("maps validation errors (list form) with field paths, message keys and parameters", async () => {
    const { fetch } = scripted(
      problem(400, {
        type: "https://alias.example/problems/validation-failed",
        status: 400,
        traceId: "00-trace",
        errors: [
          { field: "Name", messageKey: "validation.min_length", params: { min: 2, bad: {} } },
          { field: "$.ice", messageKey: "validation.ice" },
          { field: "email" },
        ],
      }),
    );
    const error = await caught(client(fetch).listAccounts({}));
    expect(error.kind).toBe("validation");
    expect(error.status).toBe(400);
    expect(error.problemType).toBe("validation-failed");
    expect(error.traceId).toBe("00-trace");
    expect(error.fieldErrors).toEqual([
      { field: "name", messageKey: "validation.min_length", params: { min: 2 } },
      { field: "ice", messageKey: "validation.ice" },
    ]);
  });

  it("keeps only whole numbers as message parameters, as in the document", async () => {
    const params = { min: 2, max: "30", half: 1.5, none: null };
    const { fetch } = scripted(
      problem(400, { errors: [{ field: "name", messageKey: "validation.min_length", params }] }),
    );
    const error = await caught(client(fetch).listAccounts({}));
    expect(error.fieldErrors[0]?.params).toEqual({ min: 2 });
  });

  it("maps validation errors in the ASP.NET dictionary form", async () => {
    const { fetch } = scripted(
      problem(400, {
        errors: { Name: ["validation.required"], CountryCode: ["validation.country_code"] },
      }),
    );
    const error = await caught(client(fetch).listAccounts({}));
    expect(error.fieldErrors).toEqual([
      { field: "name", messageKey: "validation.required" },
      { field: "countryCode", messageKey: "validation.country_code" },
    ]);
  });

  it.each([
    [403, {}, {}, "forbidden"],
    [404, { type: "/problems/not-found" }, {}, "not-found"],
    [
      409,
      { type: "/problems/duplicate-code", messageKey: "crm.accounts.code_duplicate" },
      {},
      "conflict",
    ],
    [409, { type: "/problems/idempotency-request-in-flight" }, {}, "in-flight"],
    [409, {}, { "Retry-After": "2" }, "in-flight"],
    [422, { type: "/problems/idempotency-key-reused" }, {}, "idempotency-key-reused"],
    [429, {}, { "Retry-After": "30" }, "rate-limited"],
    [500, { traceId: "00-x" }, {}, "server"],
  ] as const)("status %i %j → %s", async (status, extra, headers, kind) => {
    const { fetch } = scripted(problem(status, { status, ...extra }, headers));
    const error = await caught(client(fetch).getAccount(account.id));
    expect(error.kind).toBe(kind);
    expect(error.status).toBe(status);
  });

  it("keeps Retry-After and the message key", async () => {
    const { fetch } = scripted(
      problem(409, { type: "/problems/duplicate-code", messageKey: "crm.accounts.code_duplicate" }),
      problem(409, { type: "/problems/idempotency-request-in-flight" }, { "Retry-After": "3" }),
    );
    const instance = client(fetch);
    const duplicate = await caught(instance.getAccount(account.id));
    expect(duplicate.messageKey).toBe("crm.accounts.code_duplicate");
    expect(duplicate.retryAfter).toBeUndefined();
    expect((await caught(instance.getAccount(account.id))).retryAfter).toBe(3);
  });

  it("maps an error page that is not problem details to a server error", async () => {
    const { fetch } = scripted(
      new Response("<html>Bad gateway</html>", {
        status: 502,
        headers: { "Content-Type": "text/html" },
      }),
    );
    const error = await caught(client(fetch).getAccount(account.id));
    expect(error.kind).toBe("server");
    expect(error.fieldErrors).toEqual([]);
  });

  it("maps a failed connection to a network error and keeps the cause", async () => {
    const cause = new TypeError("Failed to fetch");
    const { fetch } = scripted(cause);
    const error = await caught(client(fetch).getAccount(account.id));
    expect(error.kind).toBe("network");
    expect(error.status).toBe(0);
    expect(error.cause).toBe(cause);
  });

  it("rethrows an abort as is (not an API error)", async () => {
    const controller = new AbortController();
    controller.abort();
    const abort = new DOMException("aborted", "AbortError");
    const { fetch } = scripted(abort);
    await expect(client(fetch).getAccount(account.id, { signal: controller.signal })).rejects.toBe(
      abort,
    );
  });

  it("rejects a 2xx body that does not match the contract", async () => {
    const { fetch } = scripted(json(200, { ...account, source: "imported" }));
    expect((await caught(client(fetch).getAccount(account.id))).kind).toBe("invalid-response");
  });

  it("treats a redirect (e.g. to an HTML sign-in page) as an invalid response", async () => {
    const { fetch } = scripted(
      new Response(null, { status: 302, headers: { Location: "/login" } }),
    );
    expect((await caught(client(fetch).getAccount(account.id))).kind).toBe("invalid-response");
  });
});

describe("401 and the session-expired flow", () => {
  it("calls onUnauthenticated when an authenticated request gets 401", async () => {
    const onUnauthenticated = vi.fn();
    const { fetch } = scripted(problem(401, { type: "/problems/unauthenticated" }));
    const client = createApiClient({ fetch, onUnauthenticated });
    client.setCompany(companyA);
    const error = await caught(client.listAccounts({}));
    expect(error.kind).toBe("unauthenticated");
    expect(onUnauthenticated).toHaveBeenCalledWith(error);
  });

  it("does not call it for the session probe or the sign-in request", async () => {
    const onUnauthenticated = vi.fn();
    const { fetch } = scripted(
      problem(401, {}),
      problem(401, {
        type: "/problems/invalid-credentials",
        messageKey: "auth.invalidCredentials",
      }),
    );
    const client = createApiClient({ fetch, onUnauthenticated });
    expect((await caught(client.me({ probe: true }))).kind).toBe("unauthenticated");
    const login = await caught(client.login({ userName: "a@b.c", password: "wrong" }));
    expect(login.kind).toBe("invalid-credentials");
    expect(login.messageKey).toBe("auth.invalidCredentials");
    expect(onUnauthenticated).not.toHaveBeenCalled();
  });

  it("maps every sign-in failure to one generic kind, and 429 to rate-limited", async () => {
    const { fetch } = scripted(
      problem(401, { title: "Unauthorized" }),
      problem(401, { messageKey: "auth.lockedOut" }),
      problem(429, {}, { "Retry-After": "60" }),
    );
    const client = createApiClient({ fetch });
    const login = () => client.login({ userName: "a@b.c", password: "p" });
    expect((await caught(login())).kind).toBe("invalid-credentials");
    // T03: a locked account is not distinguished from a wrong password, whatever the body says.
    expect((await caught(login())).kind).toBe("invalid-credentials");
    const limited = await caught(login());
    expect(limited.kind).toBe("rate-limited");
    expect(limited.retryAfter).toBe(60);
  });

  it("forgets the antiforgery token after a 401", async () => {
    const { fetch, calls } = scripted(
      json(200, token),
      noContent(),
      problem(401, {}),
      json(200, { ...token, requestToken: "af-2" }),
      noContent(),
    );
    const client = createApiClient({ fetch });
    await client.logout();
    await caught(client.me());
    await client.logout();
    expect(calls[3]?.url).toBe("/api/v1/auth/antiforgery");
    expect(calls[4]?.headers.get("X-XSRF-TOKEN")).toBe("af-2");
  });
});

describe("Idempotency-Key on create", () => {
  it("sends the attempt's key and reuses it when the same attempt is retried", async () => {
    const keys = ["11111111-1111-4111-8111-111111111111", "22222222-2222-4222-8222-222222222222"];
    const attempt = createIdempotentAttempt(() => keys.shift() ?? "unexpected");
    const { fetch, calls } = scripted(
      json(200, token),
      new TypeError("Failed to fetch"),
      json(201, account),
      json(201, account),
    );
    const client = createApiClient({ fetch });
    client.setCompany(companyA);
    const first = await caught(
      client.createAccount(body, { idempotencyKey: attempt.keyFor(body) }),
    );
    expect(first.kind).toBe("network");
    // Retry of the same attempt, body with the same content in another key order.
    await client.createAccount(body, {
      idempotencyKey: attempt.keyFor({ countryCode: "MA", name: body.name }),
    });
    attempt.settle();
    await client.createAccount(body, { idempotencyKey: attempt.keyFor(body) });
    expect(calls.slice(1).map((call) => call.headers.get("Idempotency-Key"))).toEqual([
      "11111111-1111-4111-8111-111111111111",
      "11111111-1111-4111-8111-111111111111",
      "22222222-2222-4222-8222-222222222222",
    ]);
    expect(calls[1]?.headers.get("Content-Type")).toBe("application/json");
    expect(JSON.parse(calls[1]?.init.body as string)).toEqual(body);
  });

  it("gets a new key when the body changes", () => {
    let counter = 0;
    const attempt = createIdempotentAttempt(() => `key-${String((counter += 1))}`);
    expect(attempt.keyFor(body)).toBe("key-1");
    expect(attempt.keyFor(body)).toBe("key-1");
    expect(attempt.keyFor({ ...body, city: "Fès" })).toBe("key-2");
  });
});

describe("no session data in web storage (ADR-0005)", () => {
  it("never reads or writes localStorage or sessionStorage", async () => {
    const touched = [
      vi.spyOn(Storage.prototype, "setItem"),
      vi.spyOn(Storage.prototype, "getItem"),
      vi.spyOn(Storage.prototype, "removeItem"),
    ];
    const { fetch } = scripted(
      noContent(),
      json(200, {
        user: { id: "u", userName: "u@x", displayName: "U" },
        memberships: [{ companyId: companyA, companyName: "A", roles: [], permissions: [] }],
      }),
      json(200, token),
      json(201, account),
      noContent(),
    );
    const client = createApiClient({ fetch });
    await client.login({ userName: "a@b.c", password: "p" });
    await client.me();
    client.setCompany(companyA);
    await client.createAccount(body, { idempotencyKey: "k" });
    await client.logout();
    for (const spy of touched) expect(spy).not.toHaveBeenCalled();
    expect(document.cookie).toBe("");
  });
});

describe("ApiError", () => {
  it("is an Error with a stable message (no server text)", () => {
    const error = new ApiError("server", { status: 500, problem: { detail: "SQL stack trace" } });
    expect(error).toBeInstanceOf(Error);
    expect(error.message).toBe("API request failed: server");
  });
});
