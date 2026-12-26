import { problemTypeName, type ApiError } from "@alias/api-client";
import { useTranslation } from "@alias/i18n";
import { requestMessageKey } from "./messages";

/**
 * Translation key (crm namespace) of the user message for the error's problem type, mapped by slug (the
 * last segment of `type`): every slug in `problemTypes` has a message in fr, en and ar. Undefined for a
 * network error, a problem without a type or an unknown slug; the caller then shows its generic text. The
 * server's `messageKey`, `title` and `detail` are never shown (not localised, may change).
 *
 * A validation failure that no form field shows (page number, search, unreadable body, idempotency key) is
 * explained by its message key instead, because its slug says only that a value is not valid (T09b).
 */
export function problemMessageKey(error: ApiError): string | undefined {
  if (error.kind === "validation") {
    const request = requestMessageKey([
      error.messageKey,
      ...error.fieldErrors.map((fieldError) => fieldError.messageKey),
    ]);
    if (request !== undefined) return request;
  }
  const name = problemTypeName(error.problemType);
  return name === undefined ? undefined : `problems.${name}`;
}

/**
 * `ErrorState` description props for a failed load: the network message, else the problem type's message,
 * else nothing (the state's generic description).
 */
export function useErrorDescription(): (error: ApiError) => { description?: string } {
  const { t } = useTranslation("crm");
  return (error) => {
    if (error.kind === "network") return { description: t("errors.network") };
    const key = problemMessageKey(error);
    return key === undefined ? {} : { description: t(key) };
  };
}
