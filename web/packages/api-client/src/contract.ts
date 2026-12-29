import type * as Api from "./generated/crm.v1";

/**
 * Wire contract of the CRM API v1 as the web app uses it (ADR-0005, ADR-0008). The committed OpenAPI document is the
 * truth (lead decision 2026-12-29): every type, path, header, problem slug and message key below comes from the types
 * generated from it, or is checked against them, so a renamed or removed part is a type error here or where it is used.
 *
 * The few places where the web app is stricter or more tolerant than the document say so, and
 * `openapi-contract.test.ts` lists them.
 */

/** T with some members typed differently. A member that T does not have (any more) is a type error. */
type With<T, Members extends { [K in keyof Members]: K extends keyof T ? unknown : never }> = Omit<
  T,
  keyof Members
> &
  Readonly<Members>;

/**
 * A request as the web app sends it: no `null`. The document allows `null` in every member of a request only because of
 * how the server reads the body; the rules then refuse it or read it as absent.
 */
type Sent<T> = { readonly [K in keyof T]: NonNullable<T[K]> };

/** Versioned base path; the SPA is served by the product host (same origin, ADR-0005). */
export const apiBasePath = "/api/v1";

/** The path of an operation of the document, below {@link apiBasePath}. */
type RouteOf<Name extends keyof Api.Operations> =
  Api.Operations[Name]["path"] extends `${typeof apiBasePath}${infer Route}` ? Route : never;

const withId = (route: `${string}{id}${string}`, id: string) =>
  route.replace("{id}", () => encodeURIComponent(id));

/** API routes relative to {@link apiBasePath}. */
export const apiRoutes = {
  login: "/auth/login" satisfies RouteOf<"login">,
  logout: "/auth/logout" satisfies RouteOf<"logout">,
  me: "/auth/me" satisfies RouteOf<"getMe">,
  antiforgery: "/auth/antiforgery" satisfies RouteOf<"getAntiforgeryToken">,
  accounts: "/crm/accounts" satisfies RouteOf<"listAccounts"> & RouteOf<"createAccount">,
  account: (id: string) => withId("/crm/accounts/{id}" satisfies RouteOf<"getAccount">, id),
} as const;

/** Header naming the active company; validated against the user's memberships on every request. */
export const companyHeader =
  "X-Alias-Company" satisfies keyof Api.Operations["listAccounts"]["headers"];
/** Idempotency header accepted by create endpoints (ADR-0008). */
export const idempotencyHeader =
  "Idempotency-Key" satisfies keyof Api.Operations["createAccount"]["headers"];
/** Antiforgery request header of the document; also used when the token response names a header of the client. */
export const defaultAntiforgeryHeader =
  "X-XSRF-TOKEN" satisfies keyof Api.Operations["createAccount"]["headers"];

/** Server-enforced maximum page size (ADR-0008); the client never asks for more. */
export const maxPageSize = 100;
/** Page size of the accounts list. */
export const defaultPageSize = 25;

// ---------------------------------------------------------------------------------------------------------
// Auth

/** Permissions used by the CRM web app (ADR-0005). The server may send others; they are kept as strings. */
export const permissions = {
  accountsRead: "crm.accounts.read",
  accountsCreate: "crm.accounts.create",
} as const;

export type Permission = string;

/** M1 roles (ADR-0005); other role names are shown as sent. */
export const knownRoles = ["TenantAdmin", "SalesManager", "SalesRep", "ReadOnly"] as const;
export type KnownRole = (typeof knownRoles)[number];

/**
 * `POST /auth/login` body (T03 contract). The user name is the e-mail address (seeder: `UserName = Email`).
 * Answer: 200 or 204 (body ignored). Every failure — unknown user, wrong password, locked out, disabled — is
 * the same generic 401 problem; 429 when rate-limited.
 */
export type LoginRequest = Sent<Api.LoginRequest>;

/**
 * The user of `/auth/me`. `id`: opaque internal id (UUID); the key of display preferences, never shown.
 *
 * MERGE DEPENDENCY (G2-05): the document still says that `userName` can be null; branch `m2/f1-core` makes it non-null.
 * After the rebase: `export type MeUser = Api.MeUser` (openapi-contract.test.ts then fails to compile as a reminder).
 */
export type MeUser = With<Api.MeUser, { userName: string }>;

/** `GET /auth/me` → 200. Companies the user belongs to, with the permissions of the user's roles in each. */
export type MeResponse = With<Api.MeResponse, { user: MeUser }>;
export type Membership = Api.MeMembership;

/** `GET /auth/antiforgery` (authenticated; anonymous → 401) → 200: the request token and the header to send it in. */
export type AntiforgeryResponse = Api.AntiforgeryTokenResponse;

// ---------------------------------------------------------------------------------------------------------
// CRM accounts (M1 §3, D-10)

export type AccountSource = Api.AccountSource;

/**
 * An account as returned by `GET /crm/accounts/{id}`, the list and `POST /crm/accounts` (201). `ice`: exactly 15 digits,
 * as text (leading zeros preserved); `countryCode`: ISO 3166-1 alpha-2; dates: ISO 8601.
 */
export type Account = Api.Account;

/**
 * `POST /crm/accounts` body. Text is trimmed by the client; empty optional fields are omitted. The company
 * comes from the `X-Alias-Company` header only (a `companyId` in the body would be ignored, AT-M1-06). The web app always
 * sends the country, which is optional in the document.
 */
export type CreateAccountRequest = With<Sent<Api.CreateAccountRequest>, { countryCode: string }>;

/** `GET /crm/accounts?search=&page=&pageSize=` query (page 1-based, pageSize ≤ {@link maxPageSize}). */
export type AccountListQuery = Api.Operations["listAccounts"]["query"];

/** Paged list (ADR-0008), the same shape for every object; `page` is 1-based. */
export type Page<T> = With<Api.AccountPage, { items: readonly T[] }>;

// ---------------------------------------------------------------------------------------------------------
// Errors (RFC 9457 problem details, ADR-0008)

/**
 * Problem type slugs: the last path segment of `type` (the T03 host sends `/problems/<slug>`; a full
 * `https://…/problems/<slug>` works too), so the client does not depend on the host name of the type URI.
 * The client maps problems by slug only; the server's `messageKey` (dotted snake_case, e.g.
 * `company.header_invalid`) is canonical on the server side but the UI does not branch on it.
 *
 * Only slugs of the document's `AliasProblemType` can stand here. A new one also needs its message in fr, en and ar
 * (`problems.<name>`, checked by problems.test.ts).
 */
export const problemTypes = {
  validation: "validation-failed",
  invalidCredentials: "invalid-credentials",
  unauthenticated: "unauthenticated",
  forbidden: "forbidden",
  notFound: "not-found",
  duplicateCode: "duplicate-code",
  idempotencyKeyReused: "idempotency-key-reused",
  idempotencyInFlight: "idempotency-request-in-flight",
  /** The only slug that triggers the antiforgery token refresh and single retry. */
  antiforgery: "antiforgery-invalid",
  rateLimited: "rate-limited",
  companyHeaderInvalid: "company-header-invalid",
  unsupportedMediaType: "unsupported-media-type",
  badRequest: "bad-request",
  methodNotAllowed: "method-not-allowed",
  conflict: "conflict",
  internalError: "internal-error",
} as const satisfies Readonly<Record<string, Api.AliasProblemType>>;

/** Name of a known problem type (key of {@link problemTypes}). */
export type ProblemTypeName = keyof typeof problemTypes;

const problemTypeNames = new Map<string, ProblemTypeName>(
  (Object.entries(problemTypes) as [ProblemTypeName, string][]).map(([name, slug]) => [slug, name]),
);

/** The name of a known problem slug (`company-header-invalid` → `companyHeaderInvalid`), else undefined. */
export function problemTypeName(slug: string | undefined): ProblemTypeName | undefined {
  return slug === undefined ? undefined : problemTypeNames.get(slug);
}

/** A field error with a message key of the document: what the server sends, and what the client's own rules give. */
export type RuleError = Api.AliasFieldError;

/**
 * One field error as read by the client: path of the field in the request body (camelCase) and a message key with
 * parameters. Any key is accepted: one that this version does not know gets a general message.
 */
export type ProblemFieldError = With<Api.AliasFieldError, { messageKey: string }>;

/**
 * Problem details as read by the client. More tolerant than the document, because an error can also come from a proxy
 * or from the framework: every member can be missing, any key is accepted, and field errors may have the ASP.NET
 * dictionary form `{ "Name": ["validation.required"] }`. `detail` and `instance` are members of RFC 9457 that our host
 * does not send. `traceId` is shown to the user as the support reference.
 */
export type ProblemDetails = Partial<
  With<Omit<Api.AliasProblem, "errors">, { messageKey: string }>
> & {
  readonly errors?: readonly ProblemFieldError[] | Readonly<Record<string, readonly string[]>>;
  readonly detail?: string;
  readonly instance?: string;
};

/** Message keys the server may send (dotted snake_case, D-34); the web app maps each to a translation. */
export const serverMessageKeys = {
  required: "validation.required",
  minLength: "validation.min_length",
  maxLength: "validation.max_length",
  email: "validation.email",
  ice: "validation.ice",
  countryCode: "validation.country_code",
  invalidCharacters: "validation.invalid_characters",
  malformedBody: "validation.malformed_body",
  idempotencyKey: "validation.idempotency_key",
  page: "validation.page",
  pageSize: "validation.page_size",
  duplicateCode: "crm.accounts.code_duplicate",
} as const satisfies Readonly<Record<string, Api.AliasMessageKey>>;
