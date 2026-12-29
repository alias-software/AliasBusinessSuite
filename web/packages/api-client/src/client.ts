import {
  apiBasePath,
  apiRoutes,
  companyHeader,
  defaultAntiforgeryHeader,
  defaultPageSize,
  idempotencyHeader,
  maxPageSize,
  type Account,
  type AccountListQuery,
  type CreateAccountRequest,
  type LoginRequest,
  type MeResponse,
  type Page,
} from "./contract";
import { ApiError, errorKindFor, parseProblem, parseRetryAfter } from "./errors";
import { isAccount, isAntiforgeryResponse, isMeResponse, isPageOf, type Guard } from "./guards";

/** Builds a same-origin, versioned API path such as `/api/v1/crm/accounts`. */
export function apiPath(path: string): string {
  if (!path.startsWith("/") || path.startsWith("//") || path.includes("\\")) {
    throw new Error(`API paths must be relative to ${apiBasePath} and start with a single '/'.`);
  }
  return `${apiBasePath}${path}`;
}

export type FetchLike = (input: string, init: RequestInit) => Promise<Response>;

export interface ApiClientOptions {
  /** Transport (default: the browser's `fetch`); tests and the dev mock pass a fake. */
  readonly fetch?: FetchLike;
  /**
   * Called when an authenticated request gets 401 (session expired, revoked or signed out elsewhere,
   * ADR-0005). Not called for the sign-in request or for the initial `me({ probe: true })`.
   */
  readonly onUnauthenticated?: (error: ApiError) => void;
  /**
   * Called before a write when the session no longer belongs to the user on screen, or that user lost the active company
   * (SEC G2-4: another person signed in from a second tab). The write is not sent and fails with `identity-changed`.
   */
  readonly onIdentityChanged?: (me: MeResponse) => void;
}

export interface RequestOptions {
  readonly signal?: AbortSignal | undefined;
}

export interface CreateOptions extends RequestOptions {
  /** `Idempotency-Key` of this attempt (see `createIdempotentAttempt`); reused on retry. */
  readonly idempotencyKey: string;
}

export interface ApiClient {
  /** Active company sent as `X-Alias-Company` on company-scoped requests (kept in memory only). */
  readonly companyId: string | undefined;
  setCompany(companyId: string | undefined): void;
  /** The user on screen (id of `/auth/me`): from then on, a write is sent only while the session is theirs (SEC G2-4). */
  setUser(userId: string | undefined): void;
  /** Forgets the antiforgery token (it is bound to the signed-in user); done on sign-in and sign-out. */
  resetAntiforgery(): void;
  login(request: LoginRequest, options?: RequestOptions): Promise<void>;
  logout(options?: RequestOptions): Promise<void>;
  /** `probe`: a 401 means "not signed in" and does not trigger `onUnauthenticated`. */
  me(options?: RequestOptions & { readonly probe?: boolean }): Promise<MeResponse>;
  listAccounts(query: AccountListQuery, options?: RequestOptions): Promise<Page<Account>>;
  getAccount(id: string, options?: RequestOptions): Promise<Account>;
  createAccount(request: CreateAccountRequest, options: CreateOptions): Promise<Account>;
}

interface SendOptions<T> {
  readonly method: "GET" | "POST";
  readonly path: string;
  readonly query?: URLSearchParams;
  readonly body?: unknown;
  /** Sends `X-Alias-Company` (CRM endpoints). */
  readonly companyScoped?: boolean;
  /** The sign-in request: no antiforgery token, 401 = invalid credentials, never `onUnauthenticated`. */
  readonly login?: boolean;
  /** 401 is an expected answer (session probe): do not call `onUnauthenticated`. */
  readonly probe?: boolean;
  readonly idempotencyKey?: string;
  readonly signal?: AbortSignal | undefined;
  /** Validates a 2xx JSON body; omitted: the body is ignored. */
  readonly guard?: Guard<T>;
}

interface AntiforgeryToken {
  readonly header: string;
  readonly token: string;
  /** The session the token belongs to; absent when no user is on screen (`setUser`). */
  readonly me?: MeResponse;
}

const stateChanging = new Set(["POST", "PUT", "PATCH", "DELETE"]);

/** A request that carries the antiforgery token: state-changing, except sign-in (no session yet). */
function sendsAntiforgery(request: { readonly method: string; readonly login?: boolean }): boolean {
  return stateChanging.has(request.method) && request.login !== true;
}

// Headers the client sets itself: an antiforgery header name equal to one of them would overwrite it (or be
// overwritten), e.g. a token sent as `X-Alias-Company` (review S4).
const reservedHeaders = new Set(
  [companyHeader, idempotencyHeader, "Accept", "Content-Type"].map((name) => name.toLowerCase()),
);

function antiforgeryHeaderName(name: string): string {
  return reservedHeaders.has(name.toLowerCase()) ? defaultAntiforgeryHeader : name;
}

function clampPageSize(size: number | undefined): number {
  if (size === undefined || !Number.isFinite(size)) return defaultPageSize;
  return Math.min(Math.max(Math.trunc(size), 1), maxPageSize);
}

/** The query of an operation; its names are checked where it is written (`satisfies`). */
function toQuery(values: Readonly<Record<string, string | number>>): URLSearchParams {
  return new URLSearchParams(
    Object.entries(values).map(([name, value]): [string, string] => [name, String(value)]),
  );
}

async function readJson(response: Response): Promise<unknown> {
  const type = response.headers.get("content-type") ?? "";
  if (response.status === 204 || !/json/i.test(type)) return undefined;
  try {
    return await response.json();
  } catch {
    return undefined;
  }
}

/**
 * Same-origin API client (ADR-0005, ADR-0008): cookie session (`credentials: "same-origin"`, nothing stored
 * in JavaScript storage), antiforgery token fetched from `/auth/antiforgery` and sent on every
 * state-changing request except sign-in, a check that the session still belongs to the user on screen each time a token is
 * fetched, `X-Alias-Company` from the active company, `Idempotency-Key` on
 * create, problem details mapped to {@link ApiError}.
 */
export function createApiClient(options: ApiClientOptions = {}): ApiClient {
  const transport: FetchLike = options.fetch ?? ((input, init) => globalThis.fetch(input, init));
  let companyId: string | undefined;
  let userId: string | undefined;
  let antiforgery: Promise<AntiforgeryToken> | undefined;

  async function send<T>(request: SendOptions<T>, antiforgeryRetry = true): Promise<T> {
    const headers = new Headers({ Accept: "application/json" });
    if (request.body !== undefined) headers.set("Content-Type", "application/json");
    if (request.companyScoped) {
      if (!companyId) throw new Error("No active company: call setCompany() first.");
      headers.set(companyHeader, companyId);
    }
    if (request.idempotencyKey !== undefined) {
      headers.set(idempotencyHeader, request.idempotencyKey);
    }
    if (sendsAntiforgery(request)) {
      const { header, token, me } = await antiforgeryToken(request.signal);
      const member = me?.memberships.some((membership) => membership.companyId === companyId);
      if (me && request.companyScoped && !member) throw identityChanged(me);
      headers.set(header, token);
    }
    const query = request.query?.toString();
    const url = apiPath(request.path) + (query ? `?${query}` : "");

    let response: Response;
    try {
      response = await transport(url, {
        method: request.method,
        headers,
        credentials: "same-origin",
        cache: "no-store",
        // The API answers 401/403, never a redirect to a sign-in page (an HTML page is not an answer).
        redirect: "manual",
        ...(request.body === undefined ? {} : { body: JSON.stringify(request.body) }),
        ...(request.signal ? { signal: request.signal } : {}),
      });
    } catch (error) {
      if (request.signal?.aborted) throw error;
      throw new ApiError("network", { cause: error });
    }

    if (response.type === "opaqueredirect" || (response.status >= 300 && response.status < 400)) {
      throw new ApiError("invalid-response", { status: response.status });
    }
    const json = await readJson(response);
    if (response.ok) {
      if (!request.guard) return undefined as T;
      if (!request.guard(json)) throw new ApiError("invalid-response", { status: response.status });
      return json;
    }

    const problem = parseProblem(json);
    const retryAfter = parseRetryAfter(response.headers.get("retry-after"));
    const kind = errorKindFor(response.status, problem, {
      login: request.login === true,
      retryAfter,
    });
    const error = new ApiError(kind, { status: response.status, problem, retryAfter });
    // Only the T03 slug `antiforgery-invalid` (kind "antiforgery") refreshes the token; any other 400
    // (validation-failed, company-header-invalid, bad-request, no type…) goes to the caller unchanged.
    if (kind === "antiforgery") {
      antiforgery = undefined;
      // The token may have expired (new key ring, other tab signed in again): fetch a new one, once —
      // only for a request that sent one (state-changing, not sign-in; review round 4 N-1). When another user signed in
      // meanwhile, the check of the new token stops the request here (SEC G2-4).
      if (antiforgeryRetry && sendsAntiforgery(request)) return send(request, false);
    }
    if (kind === "unauthenticated") {
      antiforgery = undefined;
      if (!request.probe) options.onUnauthenticated?.(error);
    }
    throw error;
  }

  function identityChanged(me: MeResponse): ApiError {
    options.onIdentityChanged?.(me);
    return new ApiError("identity-changed");
  }

  /**
   * Fetches a token, then asks whose session it belongs to. In this order: the server binds a token to its user, so one
   * that was fetched before the check cannot be used by somebody who signs in after it. The check runs for every new
   * token, not only after a rejection: the first write of a tab has no token yet, so nothing would be rejected.
   */
  async function fetchToken(): Promise<AntiforgeryToken> {
    const body = await send({
      method: "GET",
      path: apiRoutes.antiforgery,
      guard: isAntiforgeryResponse,
    });
    const token = { header: antiforgeryHeaderName(body.headerName), token: body.requestToken };
    if (userId === undefined) return token;
    const me = await send({ method: "GET", path: apiRoutes.me, guard: isMeResponse });
    if (me.user.id !== userId) throw identityChanged(me);
    return { ...token, me };
  }

  // Not tied to the caller's signal: other requests may share this token request.
  function antiforgeryToken(signal: AbortSignal | undefined): Promise<AntiforgeryToken> {
    if (!antiforgery) {
      const request = fetchToken().catch((error: unknown) => {
        // Not the token of a later request (sign-in, another user on screen).
        if (antiforgery === request) antiforgery = undefined;
        throw error;
      });
      antiforgery = request;
    }
    signal?.throwIfAborted();
    return antiforgery;
  }

  return {
    get companyId() {
      return companyId;
    },
    setCompany(id) {
      companyId = id;
    },
    setUser(id) {
      if (id === userId) return;
      userId = id;
      antiforgery = undefined;
    },
    resetAntiforgery() {
      antiforgery = undefined;
    },
    async login(body, { signal } = {}) {
      await send({ method: "POST", path: apiRoutes.login, body, login: true, signal });
      // The antiforgery token is bound to the user: a token from before sign-in is no longer valid.
      antiforgery = undefined;
    },
    async logout({ signal } = {}) {
      try {
        await send({ method: "POST", path: apiRoutes.logout, signal });
      } finally {
        antiforgery = undefined;
      }
    },
    me({ signal, probe = false } = {}) {
      return send({ method: "GET", path: apiRoutes.me, guard: isMeResponse, probe, signal });
    },
    listAccounts({ search: text, page, pageSize }, { signal } = {}) {
      const search = text?.trim();
      return send({
        method: "GET",
        path: apiRoutes.accounts,
        query: toQuery({
          ...(search ? ({ search } satisfies AccountListQuery) : {}),
          ...({
            page: Math.max(1, Math.trunc(page ?? 1)),
            pageSize: clampPageSize(pageSize),
          } satisfies AccountListQuery),
        }),
        companyScoped: true,
        guard: isPageOf(isAccount),
        signal,
      });
    },
    getAccount(id, { signal } = {}) {
      return send({
        method: "GET",
        path: apiRoutes.account(id),
        companyScoped: true,
        guard: isAccount,
        signal,
      });
    },
    createAccount(body, { idempotencyKey, signal }) {
      return send({
        method: "POST",
        path: apiRoutes.accounts,
        body,
        companyScoped: true,
        idempotencyKey,
        guard: isAccount,
        signal,
      });
    },
  };
}
