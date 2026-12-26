// @alias/api-client — typed, same-origin client of the product API (ADR-0005, ADR-0008). Hand-written from
// the M1 §4 contract (contract.ts) until T05 commits the OpenAPI document; the types are then generated and
// compared with contract.ts.
export * from "./contract";
export {
  accountFields,
  accountRules,
  accountSearchError,
  accountSearchMax,
  emptyAccountDraft,
  isValidEmail,
  normalizeAccountDraft,
  toCreateAccountRequest,
  validateAccountDraft,
  type AccountDraft,
  type AccountField,
} from "./account-rules";
export {
  apiPath,
  createApiClient,
  type ApiClient,
  type ApiClientOptions,
  type CreateOptions,
  type FetchLike,
  type RequestOptions,
} from "./client";
export { countryCodes, isCountryCode } from "./countries";
export { ApiError, isApiError, normaliseFieldPath, problemSlug, type ApiErrorKind } from "./errors";
export {
  canonicalJson,
  createIdempotentAttempt,
  randomUuid,
  type IdempotentAttempt,
} from "./idempotency";
