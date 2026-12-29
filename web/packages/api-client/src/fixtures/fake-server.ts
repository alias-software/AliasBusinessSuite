// DEV AND TEST ONLY. An in-memory fake of the CRM API v1 with SYNTHETIC data. Its routes, answers and problems have the
// types generated from the OpenAPI document, so that it cannot keep a member the host no longer sends. Imported by tests and by the CRM dev entry (web/apps/crm/fixtures/dev.html) only; the
// production entry never imports it (ESLint no-restricted-imports on `**/fixtures/**`; the CRM build's
// check-dist fails if the marker header name below appears in the bundle).
import {
  accountSearchError,
  emptyAccountDraft,
  normalizeAccountDraft,
  validateAccountDraft,
} from "../account-rules";
import type { FetchLike } from "../client";
import {
  apiBasePath,
  apiRoutes,
  companyHeader,
  defaultAntiforgeryHeader,
  idempotencyHeader,
  maxPageSize,
  permissions,
  problemTypes,
  serverMessageKeys,
  type Account,
  type AccountListQuery,
  type CreateAccountRequest,
  type LoginRequest,
  type MeResponse,
  type ProblemDetails,
  type RuleError,
} from "../contract";
import type * as Api from "../generated/crm.v1";
import { canonicalJson } from "../idempotency";
import { hasInvalidNameCharacter, trimText } from "../unicode-text";

/** Header set on every fake response; also the production-bundle marker checked by check-dist. */
export const fakeApiMarker = "x-alias-fake-api";

export interface FakeCompany {
  readonly id: string;
  readonly name: string;
}

export interface FakeUser {
  readonly id: string;
  readonly email: string;
  readonly password: string;
  readonly displayName: string;
  readonly memberships: readonly {
    readonly companyId: string;
    readonly roles: readonly string[];
  }[];
}

export interface FakeAccount extends Account {
  readonly companyId: string;
}

/** Role → permissions (ADR-0005, M1 roles). */
export const fakeRolePermissions: Readonly<Record<string, readonly string[]>> = {
  TenantAdmin: [
    permissions.accountsRead,
    permissions.accountsCreate,
    "connect.sync.run",
    "core.audit.read",
    "core.users.manage",
  ],
  SalesManager: [permissions.accountsRead, permissions.accountsCreate, "connect.sync.run"],
  SalesRep: [permissions.accountsRead, permissions.accountsCreate],
  ReadOnly: [permissions.accountsRead],
};

export interface RecordedRequest {
  readonly method: string;
  /** Path below `/api/v1`, e.g. `/crm/accounts`. */
  readonly path: string;
  readonly query: URLSearchParams;
  readonly headers: Headers;
  readonly credentials: RequestCredentials | undefined;
  readonly body: unknown;
}

export interface FakeResponse {
  readonly status: number;
  readonly problem?: ProblemDetails;
  readonly body?: unknown;
  readonly headers?: Readonly<Record<string, string>>;
}

export interface RequestMatch {
  readonly method?: string;
  /** Exact path below `/api/v1`, or a pattern. */
  readonly path: string | RegExp;
}

export interface FakeApiOptions {
  readonly companies?: readonly FakeCompany[];
  readonly users?: readonly FakeUser[];
  readonly accounts?: readonly FakeAccount[];
  /** Answers every request after this delay (dev mode: makes loading states visible). */
  readonly latencyMs?: number;
  /** Failed sign-ins before the lockout answer (ADR-0005: 5). */
  readonly lockoutThreshold?: number;
}

export interface FakeApi {
  readonly fetch: FetchLike;
  /** Every request received, in order. */
  readonly requests: RecordedRequest[];
  /** Accounts of a company, in list order. */
  accountsOf(companyId: string): FakeAccount[];
  signedInUserId(): string | undefined;
  /** Signs the user in without a request (tests that start in the app). */
  signIn(email: string): void;
  /** Ends the session on the server side (expiry, revocation): the next request gets 401. */
  expireSession(): void;
  /** Replaces a user's roles in a company (permission revalidation on the next request). */
  setRoles(userId: string, companyId: string, roles: readonly string[]): void;
  /** The next matching request fails: a network error, or the given response (one-shot). */
  failNext(match: RequestMatch, failure: "network" | FakeResponse): void;
  /** Holds matching requests until `release()` (loading states). */
  hold(match: RequestMatch): { release(): void };
}

// ---------------------------------------------------------------------------------------------------------
// Synthetic demo data (fictitious companies, people and identifiers; M1 §8 names for the companies)

/** Synthetic pass phrase of every demo user (not a secret: fake server only). */
export const demoPassphrase = "synthetic demo only";
export const demoCompanies = {
  atlas: { id: "0190f3a0-0000-7000-8000-00000000a71a", name: "Atlas Démo SARL" },
  oasis: { id: "0190f3a0-0000-7000-8000-0000000005a5", name: "Oasis Démo SA" },
} as const satisfies Record<string, FakeCompany>;

const atlas = demoCompanies.atlas.id;
const oasis = demoCompanies.oasis.id;

function demoUser(
  index: number,
  login: string,
  displayName: string,
  memberships: FakeUser["memberships"],
): FakeUser {
  return {
    id: `0190f3a0-0000-7000-8000-0000000000${String(index).padStart(2, "0")}`,
    email: `${login}@demo.alias.example`,
    password: demoPassphrase,
    displayName,
    memberships,
  };
}

export const demoUsers = {
  admin: demoUser(1, "tenant.admin", "Salma Idrissi", [
    { companyId: atlas, roles: ["TenantAdmin"] },
    { companyId: oasis, roles: ["TenantAdmin"] },
  ]),
  manager: demoUser(2, "sales.manager", "Karim Alaoui", [
    { companyId: atlas, roles: ["SalesManager"] },
  ]),
  rep: demoUser(3, "sales.rep", "Yasmine Benali", [{ companyId: atlas, roles: ["SalesRep"] }]),
  readOnly: demoUser(4, "read.only", "Omar Tazi", [{ companyId: atlas, roles: ["ReadOnly"] }]),
  multi: demoUser(5, "multi.company", "Nadia Berrada", [
    { companyId: atlas, roles: ["SalesRep"] },
    { companyId: oasis, roles: ["SalesManager"] },
  ]),
  none: demoUser(6, "no.company", "Hamza Chraibi", []),
} as const satisfies Record<string, FakeUser>;

const atlasNames = [
  ["Sahara Emballages SA", "SAH-0142", "Casablanca"],
  ["Noria Logistique Nord SARL", "NOR-0007", "Tanger"],
  ["Argan Primeurs SARL", "ARG-0031", "Agadir"],
  ["Zellige Matériaux SA", null, "Fès"],
  ["Oued Textile SARL", "OUE-0410", "Fès"],
  ["Riad Hôtellerie Groupe", "RIA-0099", "Marrakech"],
  ["Atlas Plasturgie SARL", "ATP-0012", "Casablanca"],
  ["Cèdre Pharma Distribution", "CED-0301", "Rabat"],
  ["Medina Négoce SARL", null, "Oujda"],
  ["Souss Agro Export", "SOU-0058", "Agadir"],
  ["Bouregreg Services SARL", "BOU-0077", "Rabat"],
  ["Ifrane Eaux Minérales SA", "IFR-0003", "Ifrane"],
  ["Tafilalet Dattes SARL", null, "Errachidia"],
  ["Kasbah Bâtiment SA", "KAS-0215", "Ouarzazate"],
  ["Rif Distribution SARL", "RIF-0002", "Tanger"],
  ["Chaouia Céréales SA", "CHA-0044", "Settat"],
  ["Doukkala Laiterie SARL", "DOU-0118", "El Jadida"],
  ["Mogador Conserves SA", "MOG-0060", "Essaouira"],
  ["Tensift Irrigation SARL", null, "Marrakech"],
  ["Gharb Agrumes SA", "GHA-0093", "Kénitra"],
  ["Saïss Mécanique SARL", "SAI-0135", "Meknès"],
  ["Lixus Pêche SA", "LIX-0026", "Larache"],
  ["Nador Port Services", "NAD-0081", "Nador"],
  ["Ziz Énergie SARL", "ZIZ-0019", "Errachidia"],
  ["Toubkal Outdoor SARL", "TOU-0205", "Marrakech"],
  ["Anfa Conseil SARL", "ANF-0150", "Casablanca"],
  ["Volubilis Oléicole SA", "VOL-0067", "Meknès"],
  ["Massa Horticulture SARL", null, "Agadir"],
] as const;

function demoAccounts(): FakeAccount[] {
  const accounts: FakeAccount[] = atlasNames.map(([name, code, city], index) => {
    const day = String(1 + (index % 28)).padStart(2, "0");
    const ice = index % 3 === 2 ? null : String(index + 1).padStart(15, "0");
    return {
      id: `0190f3a1-0000-7000-8000-${String(index + 1).padStart(12, "0")}`,
      companyId: atlas,
      name,
      code,
      ice,
      email: index % 4 === 0 ? null : `contact${String(index + 1)}@exemple.invalid`,
      phone: index % 5 === 0 ? null : `+212 5 22 00 ${String(10 + index).padStart(2, "0")} 00`,
      city,
      countryCode: "MA",
      source: index % 6 === 1 ? "erp" : "manual",
      createdAt: `2026-11-${day}T09:15:00+00:00`,
      updatedAt: `2026-11-${day}T09:15:00+00:00`,
    };
  });
  accounts.push({
    id: "0190f3a1-0000-7000-8000-0000000005a1",
    companyId: oasis,
    name: "Draa Services SARL",
    code: "OAS-001",
    ice: "000000000000040",
    email: null,
    phone: null,
    city: "Ouarzazate",
    countryCode: "MA",
    source: "manual",
    createdAt: "2026-11-20T10:00:00+00:00",
    updatedAt: "2026-11-20T10:00:00+00:00",
  });
  return accounts;
}

/** The default synthetic data set (two companies, one user per role, 28 + 1 accounts). */
export function demoData(): Required<Pick<FakeApiOptions, "companies" | "users" | "accounts">> {
  return {
    companies: Object.values(demoCompanies),
    users: Object.values(demoUsers),
    accounts: demoAccounts(),
  };
}

// ---------------------------------------------------------------------------------------------------------
// Problem message keys (top-level `messageKey`, dotted snake_case, canonical on the server). The T03 ones are
// copied from tests/Alias.Crm.IntegrationTests/Auth/T03Contract.cs (`Problems`); the CRM ones are T05
// assumptions until the accounts API exists. The client never branches on them (it maps by slug).

export const fakeProblemMessageKeys = {
  loginFailed: "auth.login.failed",
  loginInvalid: "auth.login.invalid_request",
  unauthenticated: "auth.required",
  forbidden: "auth.forbidden",
  companyDenied: "company.access_denied",
  companyHeaderInvalid: "company.header_invalid",
  antiforgeryInvalid: "auth.antiforgery_invalid",
  notFound: "resource.not_found",
  /**
   * Framework problems for an unmapped route or method (status-code pages). Not produced by the fake: on
   * the T03 host the deny-all fallback policy answers 401/403 first (round 5 L-1); kept for the contract.
   */
  routeNotFound: "error.not_found",
  methodNotAllowed: "error.method_not_allowed",
  // T05 assumptions
  validationFailed: "validation.failed",
  duplicateCode: "crm.accounts.code_duplicate",
  idempotencyKeyReused: "idempotency.key_reused",
} as const satisfies Readonly<Record<string, Api.AliasMessageKey>>;

const keys = fakeProblemMessageKeys;
const guidPattern = /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i;
const emptyGuid = "00000000-0000-0000-0000-000000000000";

/** Like QueryValues.TryReadInt: digits with an optional sign, 32-bit; a repeated parameter is refused. */
function intParameter(
  query: URLSearchParams,
  name: keyof AccountListQuery,
  fallback: number,
): number | undefined {
  const values = query.getAll(name);
  if (values.length === 0) return fallback;
  const [text = ""] = values;
  const value = Number(text);
  return values.length === 1 && /^[+-]?\d+$/.test(text) && value >= -(2 ** 31) && value < 2 ** 31
    ? value
    : undefined;
}

/** Codes that differ by case or composition are the same code (D-40); approximates PostgreSQL's casefold. */
const codeKey = (code: string) =>
  code.normalize("NFC").toUpperCase().toLowerCase().replaceAll("\u03c2", "\u03c3").normalize("NFC");

/** The host's timestamps: offset `+00:00` and PostgreSQL's microseconds. */
const serverTime = (time: Date) => time.toISOString().replace("Z", "001+00:00");

// ---------------------------------------------------------------------------------------------------------

const collator = new Intl.Collator("fr", { sensitivity: "base" });

function matches(match: RequestMatch, method: string, path: string): boolean {
  if (match.method !== undefined && match.method !== method) return false;
  return typeof match.path === "string" ? match.path === path : match.path.test(path);
}

const isAccountPath = (path: string) =>
  path.startsWith(apiRoutes.account("")) && guidPattern.test(idOf(path));
const idOf = (path: string) => path.slice(apiRoutes.account("").length);

/** The method of an operation, checked against the document. */
const methodOf = <Name extends keyof Api.Operations>(
  _name: Name,
  method: Api.Operations[Name]["method"],
): string => method;

/** A success with the body that the document gives for the operation. */
const ok = <
  Name extends keyof Api.Operations,
  Status extends keyof Api.Operations[Name]["responses"],
>(
  _name: Name,
  status: Status & number,
  body: Api.Operations[Name]["responses"][Status],
  headers?: Readonly<Record<string, string>>,
): FakeResponse => ({
  status,
  ...(body === undefined ? {} : { body }),
  ...(headers ? { headers } : {}),
});

/** Methods of a known route; any other method, or an unknown route, meets the deny-all fallback policy. */
function allowedMethods(path: string): readonly string[] | undefined {
  switch (path) {
    case apiRoutes.login:
      return [methodOf("login", "POST")];
    case apiRoutes.logout:
      return [methodOf("logout", "POST")];
    case apiRoutes.me:
      return [methodOf("getMe", "GET")];
    case apiRoutes.antiforgery:
      return [methodOf("getAntiforgeryToken", "GET")];
    case apiRoutes.accounts:
      return [methodOf("listAccounts", "GET"), methodOf("createAccount", "POST")];
    default:
      // Route constraint {id:guid}: another text is no route, so 403 (deny-all), not 404.
      return isAccountPath(path) ? [methodOf("getAccount", "GET")] : undefined;
  }
}

/** Permission a CRM endpoint requires (undefined: not a CRM endpoint, no company context needed). */
function requiredPermission(method: string, path: string): string | undefined {
  if (path === apiRoutes.accounts) {
    if (method === "GET") return permissions.accountsRead;
    if (method === "POST") return permissions.accountsCreate;
  }
  if (method === "GET" && isAccountPath(path)) return permissions.accountsRead;
  return undefined;
}

function abortError(): DOMException {
  return new DOMException("The operation was aborted.", "AbortError");
}

/** Creates a fake API; defaults to {@link demoData}. */
export function createFakeApi(options: FakeApiOptions = {}): FakeApi {
  const defaults = demoData();
  const companies = options.companies ?? defaults.companies;
  // Mutable copies: roles can change during a test (permission revalidation).
  const users = (options.users ?? defaults.users).map((user) => ({
    ...user,
    memberships: user.memberships.map((membership) => ({
      companyId: membership.companyId,
      roles: [...membership.roles],
    })),
  }));
  const accounts: FakeAccount[] = [...(options.accounts ?? defaults.accounts)];
  const lockoutThreshold = options.lockoutThreshold ?? 5;
  const requests: RecordedRequest[] = [];
  const failures = new Map<string, number>();
  const idempotency = new Map<string, { fingerprint: string; response: FakeResponse }>();
  const oneShot: { match: RequestMatch; failure: "network" | FakeResponse }[] = [];
  const holds: { match: RequestMatch; gate: Promise<void> }[] = [];
  let session: { userId: string; token: string } | undefined;
  let sequence = 0;

  const next = () => (sequence += 1);
  const traceId = () => `00-fake-trace-${String(next()).padStart(6, "0")}`;
  // Like the T03 host: type "/problems/<slug>", a top-level messageKey and a traceId on every problem.
  const problem = (
    status: number,
    type: Api.AliasProblemType,
    messageKey: Api.AliasMessageKey,
    extra: Pick<Api.AliasProblem, "errors"> = {},
  ): FakeResponse => {
    const body: Api.AliasProblem = {
      type: `/problems/${type}`,
      title: `Synthetic problem: ${type}`,
      status,
      messageKey,
      traceId: traceId(),
      ...extra,
    };
    return { status, problem: body };
  };

  const userById = (id: string | undefined) => users.find((user) => user.id === id);

  function me(user: (typeof users)[number]): MeResponse {
    return {
      user: { id: user.id, userName: user.email, displayName: user.displayName },
      memberships: user.memberships.map((membership) => ({
        companyId: membership.companyId,
        companyName: companies.find((company) => company.id === membership.companyId)?.name ?? "—",
        roles: [...membership.roles],
        permissions: [
          ...new Set(membership.roles.flatMap((role) => fakeRolePermissions[role] ?? [])),
        ],
      })),
    };
  }

  function sorted(companyId: string): FakeAccount[] {
    return accounts
      .filter((account) => account.companyId === companyId)
      .sort((a, b) => collator.compare(a.name, b.name));
  }

  function publicAccount(account: FakeAccount): Account {
    return {
      id: account.id,
      name: account.name,
      code: account.code,
      ice: account.ice,
      email: account.email,
      phone: account.phone,
      city: account.city,
      countryCode: account.countryCode,
      source: account.source,
      createdAt: account.createdAt,
      updatedAt: account.updatedAt,
    };
  }

  function handle(
    method: string,
    path: string,
    query: URLSearchParams,
    headers: Headers,
    body: unknown,
  ): FakeResponse {
    if (method === "POST" && path === apiRoutes.login) {
      const login = body as Partial<Record<keyof LoginRequest, unknown>> | null;
      // T03: a body without a user name or password is a 400, not a sign-in failure.
      if (
        typeof login?.userName !== "string" ||
        login.userName.trim() === "" ||
        typeof login.password !== "string" ||
        login.password === ""
      ) {
        return problem(400, problemTypes.validation, keys.loginInvalid);
      }
      const email = login.userName.trim().toLowerCase();
      const failed = failures.get(email) ?? 0;
      const user = users.find((candidate) => candidate.email === email);
      // T03: unknown user, wrong password and locked out (after 5 failures) get the same generic 401.
      // An unknown user has no password, so a non-empty password never matches it.
      if (login.password !== user?.password || failed >= lockoutThreshold) {
        failures.set(email, failed + 1);
        return problem(401, problemTypes.invalidCredentials, keys.loginFailed);
      }
      failures.delete(email);
      session = { userId: user.id, token: `fake-af-${String(next())}` };
      return ok("login", 204, undefined);
    }

    // T03 order: authentication (401) → company context (400/403) → fallback policy (403) → permission (403)
    // → antiforgery (400) → endpoint.
    const user = userById(session?.userId);
    if (!session || !user) return problem(401, problemTypes.unauthenticated, keys.unauthenticated);

    // Company context: checked on every authenticated request that carries the header, whatever the path.
    const header = headers.get(companyHeader);
    if (header !== null && (!guidPattern.test(header) || header === emptyGuid)) {
      return problem(400, problemTypes.companyHeaderInvalid, keys.companyHeaderInvalid);
    }
    // A GUID is case-insensitive: matched once here, then the membership's own id is the company of every
    // lookup below (list, detail, create, duplicate codes, idempotency scope; review round 4 N-2).
    const membership =
      header === null
        ? undefined
        : user.memberships.find(
            (candidate) => candidate.companyId.toLowerCase() === header.toLowerCase(),
          );
    if (header !== null && !membership) {
      return problem(403, problemTypes.forbidden, keys.companyDenied);
    }
    const companyId = membership?.companyId ?? null;

    // Deny-all FallbackPolicy of the T03 host (PermissionPolicies.Configure, review round 5 L-1): a request
    // without an endpoint of its own (unknown route, or a known path with another method) is denied by the
    // authorization middleware, before antiforgery: 401 above when signed out, 403 here. Never 404 or 405.
    if (!allowedMethods(path)?.includes(method)) {
      return problem(403, problemTypes.forbidden, keys.forbidden);
    }
    const granted = new Set(membership?.roles.flatMap((role) => fakeRolePermissions[role] ?? []));

    // Authorization: every /crm/** endpoint needs a permission in the active company; no company → 403.
    const required = requiredPermission(method, path);
    if (required !== undefined && !granted.has(required)) {
      return problem(403, problemTypes.forbidden, keys.forbidden);
    }

    if (method !== "GET" && headers.get(defaultAntiforgeryHeader) !== session.token) {
      return problem(400, problemTypes.antiforgery, keys.antiforgeryInvalid);
    }
    if (method === "GET" && path === apiRoutes.antiforgery) {
      return ok("getAntiforgeryToken", 200, {
        headerName: defaultAntiforgeryHeader,
        requestToken: session.token,
      });
    }
    if (method === "GET" && path === apiRoutes.me) return ok("getMe", 200, me(user));
    if (method === "POST" && path === apiRoutes.logout) {
      session = undefined;
      return ok("logout", 204, undefined);
    }

    // Unreachable (every /crm endpoint has a permission, which needs a company): narrows the types.
    if (companyId === null || required === undefined) {
      return problem(403, problemTypes.forbidden, keys.forbidden);
    }

    if (method === "GET" && path === apiRoutes.accounts) {
      const page = intParameter(query, "page", 1) ?? 0;
      const pageSize = intParameter(query, "pageSize", 25) ?? 0;
      const errors: RuleError[] = [];
      if (page < 1) errors.push({ field: "page", messageKey: serverMessageKeys.page });
      if (pageSize < 1 || pageSize > maxPageSize) {
        errors.push({ field: "pageSize", messageKey: serverMessageKeys.pageSize });
      }
      const term = trimText(query.get("search" satisfies keyof AccountListQuery) ?? "");
      if (hasInvalidNameCharacter(term)) {
        errors.push({ field: "search", messageKey: serverMessageKeys.invalidCharacters });
      } else {
        const tooLong = accountSearchError(term);
        if (tooLong) errors.push(tooLong);
      }
      if (errors.length > 0) {
        return problem(400, problemTypes.validation, keys.validationFailed, { errors });
      }
      const search = term.toLocaleLowerCase("fr");
      const all = sorted(companyId).filter(
        (account) =>
          search.length === 0 ||
          account.name.toLocaleLowerCase("fr").includes(search) ||
          (account.code ?? "").toLocaleLowerCase("fr").includes(search),
      );
      const items = all.slice((page - 1) * pageSize, page * pageSize).map(publicAccount);
      return ok("listAccounts", 200, { items, page, pageSize, totalCount: all.length });
    }

    if (method === "GET" && isAccountPath(path)) {
      const id = idOf(path).toLowerCase();
      const account = accounts.find(
        (candidate) => candidate.id === id && candidate.companyId === companyId,
      );
      // Another company's account is indistinguishable from an unknown id (AT-M1-06).
      return account
        ? ok("getAccount", 200, publicAccount(account))
        : problem(404, problemTypes.notFound, keys.notFound);
    }

    if (method === "POST" && path === apiRoutes.accounts) {
      const key = headers.get(idempotencyHeader);
      // Like the host: 1 to 200 visible ASCII characters (not necessarily a UUID).
      if (key !== null && !/^[!-~]{1,200}$/.test(key)) {
        return problem(400, problemTypes.validation, keys.validationFailed, {
          errors: [{ field: idempotencyHeader, messageKey: serverMessageKeys.idempotencyKey }],
        });
      }
      const scope = key ? `${user.id}|${companyId}|crm.accounts.create|${key}` : undefined;
      const fingerprint = canonicalJson(body);
      const stored = scope ? idempotency.get(scope) : undefined;
      if (stored) {
        return stored.fingerprint === fingerprint
          ? stored.response
          : problem(422, problemTypes.idempotencyKeyReused, keys.idempotencyKeyReused);
      }
      const response = create(companyId, body);
      // Only a success is kept: the host rolls the key back with a refused request.
      if (scope && response.status < 300) idempotency.set(scope, { fingerprint, response });
      return response;
    }

    // Unreachable: every allowed method of a known route is handled above.
    return problem(403, problemTypes.forbidden, keys.forbidden);
  }

  function create(companyId: string, body: unknown): FakeResponse {
    const input = (typeof body === "object" && body !== null ? body : {}) as Partial<
      Record<keyof CreateAccountRequest, unknown>
    >;
    const text = (key: keyof CreateAccountRequest) =>
      typeof input[key] === "string" ? input[key] : "";
    const draft = normalizeAccountDraft({
      name: text("name"),
      code: text("code"),
      ice: text("ice"),
      email: text("email"),
      phone: text("phone"),
      city: text("city"),
      countryCode:
        typeof input.countryCode === "string" ? input.countryCode : emptyAccountDraft.countryCode,
    });
    const errors = validateAccountDraft(draft);
    if (errors.length > 0) {
      return problem(400, problemTypes.validation, keys.validationFailed, { errors });
    }
    const code = draft.code || null;
    if (
      code &&
      accounts.some(
        (account) =>
          account.companyId === companyId &&
          account.code !== null &&
          codeKey(account.code) === codeKey(code),
      )
    ) {
      return problem(409, problemTypes.duplicateCode, keys.duplicateCode, {
        errors: [{ field: "code", messageKey: serverMessageKeys.duplicateCode }],
      });
    }
    const now = serverTime(new Date());
    const id = `0190f3a2-0000-7000-8000-${String(next()).padStart(12, "0")}`;
    const account: FakeAccount = {
      id,
      companyId,
      name: draft.name,
      code,
      ice: draft.ice || null,
      email: draft.email || null,
      phone: draft.phone || null,
      city: draft.city || null,
      countryCode: draft.countryCode,
      source: "manual",
      createdAt: now,
      updatedAt: now,
    };
    accounts.push(account);
    return ok("createAccount", 201, publicAccount(account), {
      Location: apiBasePath + apiRoutes.account(id),
    });
  }

  function toResponse(result: FakeResponse): Response {
    const headers = new Headers(result.headers);
    headers.set(fakeApiMarker, "1");
    if (result.problem) {
      headers.set("Content-Type", "application/problem+json");
      return new Response(JSON.stringify(result.problem), { status: result.status, headers });
    }
    if (result.body === undefined) return new Response(null, { status: result.status, headers });
    headers.set("Content-Type", "application/json; charset=utf-8");
    return new Response(JSON.stringify(result.body), { status: result.status, headers });
  }

  const fetch: FetchLike = async (input, init) => {
    const url = new URL(input, "http://fake.invalid");
    if (!url.pathname.startsWith(`${apiBasePath}/`))
      throw new TypeError(`Fake API: unexpected URL ${input}`);
    const path = url.pathname.slice(apiBasePath.length);
    const method = (init.method ?? "GET").toUpperCase();
    const headers = new Headers(init.headers);
    const body: unknown = typeof init.body === "string" ? JSON.parse(init.body) : undefined;
    requests.push({
      method,
      path,
      query: url.searchParams,
      headers,
      credentials: init.credentials,
      body,
    });

    const signal = init.signal ?? undefined;
    const waitFor = async (gate: Promise<void>) => {
      if (!signal) return gate;
      if (signal.aborted) throw abortError();
      return Promise.race([
        gate,
        new Promise<never>((_resolve, reject) => {
          signal.addEventListener(
            "abort",
            () => {
              reject(abortError());
            },
            { once: true },
          );
        }),
      ]);
    };
    if (options.latencyMs)
      await waitFor(new Promise((resolve) => setTimeout(resolve, options.latencyMs)));
    for (const held of holds.filter((candidate) => matches(candidate.match, method, path))) {
      await waitFor(held.gate);
    }
    if (signal?.aborted) throw abortError();

    const index = oneShot.findIndex((candidate) => matches(candidate.match, method, path));
    if (index >= 0) {
      const [{ failure }] = oneShot.splice(index, 1) as [(typeof oneShot)[number]];
      if (failure === "network") throw new TypeError("Failed to fetch");
      return toResponse(failure);
    }
    return toResponse(handle(method, path, url.searchParams, headers, body));
  };

  return {
    fetch,
    requests,
    accountsOf: sorted,
    signedInUserId: () => session?.userId,
    signIn(email) {
      const user = users.find((candidate) => candidate.email === email);
      if (!user) throw new Error(`Fake API: unknown user ${email}`);
      session = { userId: user.id, token: `fake-af-${String(next())}` };
    },
    expireSession() {
      session = undefined;
    },
    setRoles(userId, companyId, roles) {
      const user = userById(userId);
      const membership = user?.memberships.find((candidate) => candidate.companyId === companyId);
      if (!membership) throw new Error("Fake API: unknown membership");
      membership.roles = [...roles];
    },
    failNext(match, failure) {
      oneShot.push({ match, failure });
    },
    hold(match) {
      let release: () => void = () => undefined;
      const gate = new Promise<void>((resolve) => {
        release = resolve;
      });
      const entry = { match, gate };
      holds.push(entry);
      return {
        release() {
          holds.splice(holds.indexOf(entry), 1);
          release();
        },
      };
    },
  };
}
