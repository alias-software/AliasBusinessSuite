/**
 * Wire contract of the CRM API v1 (M1 milestone §3/§4, ADR-0005, ADR-0008) — hand-written for T07b/T08.
 *
 * Every type, path, header name and message key the web app relies on lives in this one file, so that T05
 * can replace it with the types generated from the committed OpenAPI document (`openapi/crm.v1.json`) and
 * check the differences in one place. The assumptions the backend must match are listed in
 * docs/milestones/M1-tasks/T08-handover.md ("API contract assumptions").
 */

/** Versioned base path; the SPA is served by the product host (same origin, ADR-0005). */
export const apiBasePath = "/api/v1";

/** API routes relative to {@link apiBasePath}. */
export const apiRoutes = {
  login: "/auth/login",
  logout: "/auth/logout",
  me: "/auth/me",
  antiforgery: "/auth/antiforgery",
  accounts: "/crm/accounts",
  account: (id: string) => `/crm/accounts/${encodeURIComponent(id)}`,
} as const;

/** Header naming the active company; validated against the user's memberships on every request. */
export const companyHeader = "X-Alias-Company";
/** Idempotency header accepted by create endpoints (ADR-0008). */
export const idempotencyHeader = "Idempotency-Key";
/** Antiforgery request header used when the token response does not name one. */
export const defaultAntiforgeryHeader = "X-XSRF-TOKEN";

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
export interface LoginRequest {
  readonly userName: string;
  readonly password: string;
}

/** `GET /auth/me` → 200. */
export interface MeResponse {
  readonly user: MeUser;
  /** Companies the user belongs to, with the permissions of the user's roles in each. */
  readonly memberships: readonly Membership[];
}

export interface MeUser {
  /** Opaque internal id (UUID); used as the key of display preferences, never shown. */
  readonly id: string;
  readonly userName: string;
  readonly displayName: string;
}

export interface Membership {
  readonly companyId: string;
  readonly companyName: string;
  readonly roles: readonly string[];
  readonly permissions: readonly Permission[];
}

/** `GET /auth/antiforgery` (authenticated; anonymous → 401) → 200: the request token for the SPA. */
export interface AntiforgeryResponse {
  /** Header to send the token in (default {@link defaultAntiforgeryHeader}). */
  readonly headerName?: string;
  readonly requestToken: string;
}

// ---------------------------------------------------------------------------------------------------------
// CRM accounts (M1 §3, D-10)

export type AccountSource = "manual" | "erp";

/** An account as returned by `GET /crm/accounts/{id}`, the list and `POST /crm/accounts` (201). */
export interface Account {
  readonly id: string;
  readonly name: string;
  readonly code: string | null;
  /** Moroccan ICE: exactly 15 digits, as text (leading zeros preserved). */
  readonly ice: string | null;
  readonly email: string | null;
  readonly phone: string | null;
  readonly city: string | null;
  /** ISO 3166-1 alpha-2. */
  readonly countryCode: string;
  readonly source: AccountSource;
  /** ISO-8601 UTC. */
  readonly createdAt: string;
  readonly updatedAt: string;
}

/**
 * `POST /crm/accounts` body. Text is trimmed by the client; empty optional fields are omitted. The company
 * comes from the `X-Alias-Company` header only (a `companyId` in the body would be ignored, AT-M1-06).
 */
export interface CreateAccountRequest {
  readonly name: string;
  readonly code?: string;
  readonly ice?: string;
  readonly email?: string;
  readonly phone?: string;
  readonly city?: string;
  readonly countryCode: string;
}

/** `GET /crm/accounts?search=&page=&pageSize=` query (page 1-based, pageSize ≤ {@link maxPageSize}). */
export interface AccountListQuery {
  readonly search?: string;
  readonly page?: number;
  readonly pageSize?: number;
}

/** Paged list (ADR-0008). */
export interface Page<T> {
  readonly items: readonly T[];
  /** 1-based. */
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

// ---------------------------------------------------------------------------------------------------------
// Errors (RFC 9457 problem details, ADR-0008)

/**
 * Problem type slugs: the last path segment of `type` (the T03 host sends `/problems/<slug>`; a full
 * `https://…/problems/<slug>` works too), so the client does not depend on the host name of the type URI.
 * The client maps problems by slug only; the server's `messageKey` (dotted snake_case, e.g.
 * `company.header_invalid`) is canonical on the server side but the UI does not branch on it.
 *
 * T03 host (`tests/Alias.Crm.IntegrationTests/Auth/AuthContract.cs`): invalid-credentials 401, validation-failed
 * 400 (login body), unsupported-media-type 415, unauthenticated 401, forbidden 403 (permission or company),
 * company-header-invalid 400, antiforgery-invalid 400, rate-limited 429 (Retry-After), not-found 404. Framework
 * problems (status-code pages, exception handler): bad-request, unauthenticated, forbidden, not-found,
 * method-not-allowed, conflict, unsupported-media-type, rate-limited, internal-error. duplicate-code and the
 * idempotency slugs are T05 assumptions.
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
} as const;

/** Name of a known problem type (key of {@link problemTypes}). */
export type ProblemTypeName = keyof typeof problemTypes;

const problemTypeNames = new Map<string, ProblemTypeName>(
  (Object.entries(problemTypes) as [ProblemTypeName, string][]).map(([name, slug]) => [slug, name]),
);

/** The name of a known problem slug (`company-header-invalid` → `companyHeaderInvalid`), else undefined. */
export function problemTypeName(slug: string | undefined): ProblemTypeName | undefined {
  return slug === undefined ? undefined : problemTypeNames.get(slug);
}

/** One field error: path of the field in the request body (camelCase) and a message key with parameters. */
export interface ProblemFieldError {
  readonly field: string;
  readonly messageKey: string;
  readonly params?: Readonly<Record<string, string | number>>;
}

/** Problem details as sent by the API. Unknown members are ignored. */
export interface ProblemDetails {
  readonly type?: string;
  readonly title?: string;
  readonly status?: number;
  readonly detail?: string;
  readonly instance?: string;
  /** Correlation id of the request, shown to the user as the support reference. */
  readonly traceId?: string;
  /** Message key of the problem as a whole (server side, dotted snake_case, e.g. `auth.login.failed`). */
  readonly messageKey?: string;
  /**
   * Field errors: the ADR-0008 list form `[{ field, messageKey, params }]`, or the ASP.NET dictionary form
   * `{ "Name": ["validation.required"] }` whose values are message keys.
   */
  readonly errors?: readonly ProblemFieldError[] | Readonly<Record<string, readonly string[]>>;
}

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
} as const;
