import { problemTypes, type ProblemDetails, type ProblemFieldError } from "./contract";

/**
 * What went wrong, for the UI:
 * - `network` — no response (offline, DNS, connection reset); safe to retry the same attempt;
 * - `unauthenticated` (401) — no or expired session (the client also calls `onUnauthenticated`);
 * - `invalid-credentials` (401 on login) — one generic sign-in failure: the server does not tell a wrong
 *   password from an unknown, locked or disabled user (T03), and neither does the UI;
 * - `forbidden` (403), `not-found` (404);
 * - `validation` (400 with field errors), `conflict` (409, e.g. duplicate code),
 *   `in-flight` (409 + Retry-After: the same idempotent request is still running),
 *   `idempotency-key-reused` (422: same key, different body);
 * - `antiforgery` (400 antiforgery-invalid, after the automatic retry), `rate-limited` (429),
 * - `identity-changed` — the write was not sent: the session now belongs to another user, or the user on screen lost the
 *   active company (the client also calls `onIdentityChanged`);
 * - `server` (5xx and anything else), `invalid-response` (2xx body that does not match the contract).
 */
export type ApiErrorKind =
  | "network"
  | "unauthenticated"
  | "invalid-credentials"
  | "forbidden"
  | "not-found"
  | "validation"
  | "conflict"
  | "in-flight"
  | "idempotency-key-reused"
  | "antiforgery"
  | "rate-limited"
  | "identity-changed"
  | "server"
  | "invalid-response";

/** A failed API call, mapped from RFC 9457 problem details (ADR-0008). */
export class ApiError extends Error {
  override readonly name = "ApiError";
  readonly kind: ApiErrorKind;
  /** HTTP status; 0 for network errors. */
  readonly status: number;
  /** Problem type slug (last segment of `type`), if any. */
  readonly problemType: string | undefined;
  /** Message key of the problem as a whole, if any. */
  readonly messageKey: string | undefined;
  /** Field errors (paths normalised to camelCase, e.g. `Name` → `name`). */
  readonly fieldErrors: readonly ProblemFieldError[];
  /** Correlation id for support. */
  readonly traceId: string | undefined;
  /** Seconds from `Retry-After`, if sent. */
  readonly retryAfter: number | undefined;

  constructor(
    kind: ApiErrorKind,
    options: {
      readonly status?: number;
      readonly problem?: ProblemDetails | undefined;
      readonly retryAfter?: number | undefined;
      readonly cause?: unknown;
    } = {},
  ) {
    super(`API request failed: ${kind}`, { cause: options.cause });
    this.kind = kind;
    this.status = options.status ?? 0;
    this.problemType = problemSlug(options.problem?.type);
    this.messageKey = options.problem?.messageKey;
    this.fieldErrors = fieldErrorsOf(options.problem);
    this.traceId = options.problem?.traceId;
    this.retryAfter = options.retryAfter;
  }
}

export function isApiError(value: unknown): value is ApiError {
  return value instanceof ApiError;
}

/** `https://host/problems/validation-failed` → `validation-failed`; undefined for a missing/blank type. */
export function problemSlug(type: string | undefined): string | undefined {
  if (!type || type === "about:blank") return undefined;
  const segments = type.split(/[/#]/).filter((segment) => segment.length > 0);
  return segments.at(-1);
}

/** `Name` → `name`, `$.countryCode` → `countryCode`, `body.Name` → `name`. */
export function normaliseFieldPath(path: string): string {
  const last =
    path
      .replace(/^\$\.?/, "")
      .split(".")
      .at(-1) ?? "";
  return last.length > 0 ? last.charAt(0).toLowerCase() + last.slice(1) : "";
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

/** The parameters of a message are whole numbers (`AliasFieldError.params`); anything else is dropped. */
function cleanParams(value: unknown): Record<string, number> | undefined {
  if (!isRecord(value)) return undefined;
  const params: Record<string, number> = {};
  for (const [key, item] of Object.entries(value)) {
    if (typeof item === "number" && Number.isInteger(item)) params[key] = item;
  }
  return params;
}

function fieldErrorsOf(problem: ProblemDetails | undefined): ProblemFieldError[] {
  const errors: unknown = problem?.errors;
  const result: ProblemFieldError[] = [];
  if (Array.isArray(errors)) {
    for (const item of errors as unknown[]) {
      if (!isRecord(item)) continue;
      const { field, messageKey, params } = item;
      if (typeof field !== "string" || typeof messageKey !== "string") continue;
      const clean = cleanParams(params);
      result.push({
        field: normaliseFieldPath(field),
        messageKey,
        ...(clean ? { params: clean } : {}),
      });
    }
  } else if (isRecord(errors)) {
    for (const [field, keys] of Object.entries(errors)) {
      if (!Array.isArray(keys)) continue;
      for (const key of keys as unknown[]) {
        if (typeof key === "string")
          result.push({ field: normaliseFieldPath(field), messageKey: key });
      }
    }
  }
  return result;
}

/** Reads a problem details body; anything else (HTML error page, empty body) gives undefined. */
export function parseProblem(value: unknown): ProblemDetails | undefined {
  if (!isRecord(value)) return undefined;
  const text = (key: string) => (typeof value[key] === "string" ? value[key] : undefined);
  const type = text("type");
  const title = text("title");
  const detail = text("detail");
  const instance = text("instance");
  // ASP.NET sends `traceId`; some middleware names it `correlationId`.
  const traceId = text("traceId") ?? text("correlationId");
  const messageKey = text("messageKey");
  const status = typeof value["status"] === "number" ? value["status"] : undefined;
  const errors = value["errors"];
  return {
    ...(type === undefined ? {} : { type }),
    ...(title === undefined ? {} : { title }),
    ...(detail === undefined ? {} : { detail }),
    ...(instance === undefined ? {} : { instance }),
    ...(traceId === undefined ? {} : { traceId }),
    ...(messageKey === undefined ? {} : { messageKey }),
    ...(status === undefined ? {} : { status }),
    ...(Array.isArray(errors) || isRecord(errors)
      ? { errors: errors as NonNullable<ProblemDetails["errors"]> }
      : {}),
  };
}

/** `Retry-After` in seconds (delta form only; HTTP dates are ignored). */
export function parseRetryAfter(value: string | null): number | undefined {
  if (value === null || !/^\d+$/.test(value.trim())) return undefined;
  return Number(value.trim());
}

/** Maps a non-2xx response to an {@link ApiError} kind. `login` marks the sign-in request. */
export function errorKindFor(
  status: number,
  problem: ProblemDetails | undefined,
  context: { readonly login?: boolean; readonly retryAfter?: number | undefined } = {},
): ApiErrorKind {
  const slug = problemSlug(problem?.type);
  switch (status) {
    case 400:
      if (slug === problemTypes.antiforgery) return "antiforgery";
      return "validation";
    case 401:
      return context.login ? "invalid-credentials" : "unauthenticated";
    case 403:
      return "forbidden";
    case 404:
      return "not-found";
    case 409:
      // ADR-0008: a concurrent duplicate in flight is a 409 with Retry-After.
      if (slug === problemTypes.idempotencyInFlight) return "in-flight";
      if (slug !== problemTypes.duplicateCode && context.retryAfter !== undefined) {
        return "in-flight";
      }
      return "conflict";
    case 422:
      return slug === problemTypes.idempotencyKeyReused ? "idempotency-key-reused" : "validation";
    case 429:
      return "rate-limited";
    default:
      return "server";
  }
}
