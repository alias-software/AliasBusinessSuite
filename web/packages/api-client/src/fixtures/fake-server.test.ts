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
        roles: ["ReadOnly"],
        permissions: ["crm.accounts.read"],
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
      { field: "code", messageKey: "crm.accounts.codeDuplicate" },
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
