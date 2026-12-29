// Generated from openapi/crm.v1.json by web/packages/api-client/scripts/openapi-types.mjs. Do not edit.
// After a change of the document: pnpm --filter @alias/api-client generate

export interface Account {
  readonly city: string | null;
  readonly code: string | null;
  readonly countryCode: string;
  readonly createdAt: string;
  readonly email: string | null;
  readonly ice: string | null;
  readonly id: string;
  readonly name: string;
  readonly phone: string | null;
  readonly source: AccountSource;
  readonly updatedAt: string;
}

export interface AccountPage {
  readonly items: readonly Account[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

export type AccountSource =
  | "manual"
  | "erp";

export interface AliasFieldError {
  /** Name of the body member, query parameter or header. */
  readonly field: string;
  readonly messageKey: AliasMessageKey;
  /** Values for the message, e.g. min or max. */
  readonly params?: Readonly<Record<string, number>>;
}

/** Every message key of a problem or a field error; the client translates it. */
export type AliasMessageKey =
  | "auth.antiforgery_invalid"
  | "auth.forbidden"
  | "auth.login.failed"
  | "auth.login.invalid_request"
  | "auth.required"
  | "company.access_denied"
  | "company.header_invalid"
  | "connect.connection.disabled"
  | "connect.sync.already_running"
  | "connect.sync.object_unsupported"
  | "connect.sync.unavailable"
  | "crm.accounts.code_duplicate"
  | "error.bad_request"
  | "error.conflict"
  | "error.forbidden"
  | "error.internal_error"
  | "error.method_not_allowed"
  | "error.not_found"
  | "error.rate_limited"
  | "error.unauthenticated"
  | "error.unsupported_media_type"
  | "idempotency.in_flight"
  | "idempotency.key_reused"
  | "rate_limit.exceeded"
  | "request.unsupported_media_type"
  | "resource.not_found"
  | "validation.country_code"
  | "validation.email"
  | "validation.failed"
  | "validation.ice"
  | "validation.idempotency_key"
  | "validation.invalid_characters"
  | "validation.malformed_body"
  | "validation.max_length"
  | "validation.min_length"
  | "validation.object_id"
  | "validation.page"
  | "validation.page_size"
  | "validation.required";

/** RFC 9457 problem details. */
export interface AliasProblem {
  /** Only with sync-already-running: the run in progress. */
  readonly activeRunId?: string;
  /** Field errors of a validation problem. */
  readonly errors?: readonly AliasFieldError[];
  readonly messageKey: AliasMessageKey;
  readonly status: number;
  /** Fixed English text for developers; never shown to users. */
  readonly title: string;
  /** Correlation id for support. */
  readonly traceId: string;
  /** /problems/<slug>, with a slug of AliasProblemType. */
  readonly type: string;
}

/** Every problem slug: the last segment of a problem's type. */
export type AliasProblemType =
  | "antiforgery-invalid"
  | "bad-request"
  | "company-header-invalid"
  | "conflict"
  | "connection-disabled"
  | "duplicate-code"
  | "forbidden"
  | "idempotency-key-reused"
  | "idempotency-request-in-flight"
  | "internal-error"
  | "invalid-credentials"
  | "method-not-allowed"
  | "not-found"
  | "rate-limited"
  | "sync-already-running"
  | "sync-unavailable"
  | "unauthenticated"
  | "unsupported-media-type"
  | "validation-failed";

export interface AntiforgeryTokenResponse {
  readonly headerName: string;
  readonly requestToken: string;
}

export interface AuditEventItem {
  readonly action: string;
  readonly actorDisplay: string;
  readonly actorId: string | null;
  readonly changes: JsonElement | null;
  readonly correlationId: string | null;
  readonly id: string;
  readonly objectId: string | null;
  readonly objectType: string | null;
  readonly occurredAt: string;
  readonly outcome: string;
}

export interface AuditEventPage {
  readonly items: readonly AuditEventItem[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

export interface ConnectionItem {
  readonly adapterProfile: string;
  readonly adapterType: string;
  readonly displayName: string;
  readonly id: string;
  readonly isEnabled: boolean;
}

export interface ConnectionPage {
  readonly items: readonly ConnectionItem[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

export interface CreateAccountRequest {
  readonly city?: string | null;
  readonly code?: string | null;
  readonly countryCode?: string | null;
  readonly email?: string | null;
  readonly ice?: string | null;
  readonly name: string | null;
  readonly phone?: string | null;
}

export type JsonElement = unknown;

export interface LoginRequest {
  readonly password: string | null;
  readonly userName: string | null;
}

export interface MeMembership {
  readonly companyId: string;
  readonly companyName: string;
  readonly permissions: readonly string[];
  readonly roles: readonly string[];
}

export interface MeResponse {
  readonly memberships: readonly MeMembership[];
  readonly user: MeUser;
}

export interface MeUser {
  readonly displayName: string;
  readonly id: string;
  readonly userName: string | null;
}

export interface StartSyncRunRequest {
  readonly connectionId: string | null;
  readonly object: string | null;
}

export interface SyncRunCounters {
  readonly created: number;
  readonly deadLettered: number;
  readonly read: number;
  readonly unchanged: number;
  readonly updated: number;
}

export interface SyncRunResponse {
  readonly connectionId: string;
  readonly counters: SyncRunCounters;
  readonly errorSummary: string | null;
  readonly finishedAt: string | null;
  readonly id: string;
  readonly object: string;
  readonly startedAt: string;
  readonly status: string;
}

/** Every operation of the API, by operationId. */
export interface Operations {
  readonly createAccount: {
    readonly method: "POST";
    readonly path: "/api/v1/crm/accounts";
    readonly headers: {
      readonly "Idempotency-Key"?: string;
      readonly "X-Alias-Company": string;
      readonly "X-XSRF-TOKEN": string;
    };
    readonly body: CreateAccountRequest;
    readonly responses: {
      readonly 201: Account;
      readonly 400: AliasProblem;
      readonly 401: AliasProblem;
      readonly 403: AliasProblem;
      readonly 409: AliasProblem;
      readonly 415: AliasProblem;
      readonly 422: AliasProblem;
    };
  };
  readonly getAccount: {
    readonly method: "GET";
    readonly path: "/api/v1/crm/accounts/{id}";
    readonly pathParameters: {
      readonly id: string;
    };
    readonly headers: {
      readonly "X-Alias-Company": string;
    };
    readonly responses: {
      readonly 200: Account;
      readonly 400: AliasProblem;
      readonly 401: AliasProblem;
      readonly 403: AliasProblem;
      readonly 404: AliasProblem;
    };
  };
  readonly getAntiforgeryToken: {
    readonly method: "GET";
    readonly path: "/api/v1/auth/antiforgery";
    readonly responses: {
      readonly 200: AntiforgeryTokenResponse;
      readonly 401: AliasProblem;
    };
  };
  readonly getMe: {
    readonly method: "GET";
    readonly path: "/api/v1/auth/me";
    readonly responses: {
      readonly 200: MeResponse;
      readonly 401: AliasProblem;
    };
  };
  readonly getSyncRun: {
    readonly method: "GET";
    readonly path: "/api/v1/connect/sync-runs/{id}";
    readonly pathParameters: {
      readonly id: string;
    };
    readonly headers: {
      readonly "X-Alias-Company": string;
    };
    readonly responses: {
      readonly 200: SyncRunResponse;
      readonly 400: AliasProblem;
      readonly 401: AliasProblem;
      readonly 403: AliasProblem;
      readonly 404: AliasProblem;
    };
  };
  readonly listAccounts: {
    readonly method: "GET";
    readonly path: "/api/v1/crm/accounts";
    readonly query: {
      readonly page?: number;
      readonly pageSize?: number;
      readonly search?: string;
    };
    readonly headers: {
      readonly "X-Alias-Company": string;
    };
    readonly responses: {
      readonly 200: AccountPage;
      readonly 400: AliasProblem;
      readonly 401: AliasProblem;
      readonly 403: AliasProblem;
    };
  };
  readonly listAuditEvents: {
    readonly method: "GET";
    readonly path: "/api/v1/core/audit-events";
    readonly query: {
      readonly objectId?: string;
      readonly page?: number;
      readonly pageSize?: number;
    };
    readonly headers: {
      readonly "X-Alias-Company": string;
    };
    readonly responses: {
      readonly 200: AuditEventPage;
      readonly 400: AliasProblem;
      readonly 401: AliasProblem;
      readonly 403: AliasProblem;
    };
  };
  readonly listConnections: {
    readonly method: "GET";
    readonly path: "/api/v1/connect/connections";
    readonly query: {
      readonly page?: number;
      readonly pageSize?: number;
    };
    readonly headers: {
      readonly "X-Alias-Company": string;
    };
    readonly responses: {
      readonly 200: ConnectionPage;
      readonly 400: AliasProblem;
      readonly 401: AliasProblem;
      readonly 403: AliasProblem;
    };
  };
  readonly login: {
    readonly method: "POST";
    readonly path: "/api/v1/auth/login";
    readonly body: LoginRequest;
    readonly responses: {
      readonly 204: undefined;
      readonly 400: AliasProblem;
      readonly 401: AliasProblem;
      readonly 415: AliasProblem;
      readonly 429: AliasProblem;
    };
  };
  readonly logout: {
    readonly method: "POST";
    readonly path: "/api/v1/auth/logout";
    readonly headers: {
      readonly "X-XSRF-TOKEN": string;
    };
    readonly responses: {
      readonly 204: undefined;
      readonly 400: AliasProblem;
      readonly 401: AliasProblem;
    };
  };
  readonly revokeUserSessions: {
    readonly method: "POST";
    readonly path: "/api/v1/core/users/{id}/revoke-sessions";
    readonly pathParameters: {
      readonly id: string;
    };
    readonly headers: {
      readonly "X-Alias-Company": string;
      readonly "X-XSRF-TOKEN": string;
    };
    readonly responses: {
      readonly 204: undefined;
      readonly 400: AliasProblem;
      readonly 401: AliasProblem;
      readonly 403: AliasProblem;
      readonly 404: AliasProblem;
    };
  };
  readonly startSyncRun: {
    readonly method: "POST";
    readonly path: "/api/v1/connect/sync-runs";
    readonly headers: {
      readonly "Idempotency-Key"?: string;
      readonly "X-Alias-Company": string;
      readonly "X-XSRF-TOKEN": string;
    };
    readonly body: StartSyncRunRequest;
    readonly responses: {
      readonly 201: SyncRunResponse;
      readonly 400: AliasProblem;
      readonly 401: AliasProblem;
      readonly 403: AliasProblem;
      readonly 404: AliasProblem;
      readonly 409: AliasProblem;
      readonly 415: AliasProblem;
      readonly 422: AliasProblem;
      readonly 503: AliasProblem;
    };
  };
}
