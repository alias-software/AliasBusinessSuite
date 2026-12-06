import { serverMessageKeys, type ProblemFieldError } from "@alias/api-client";
import type { FieldError } from "@alias/ui";

// Server message keys (ADR-0008) → translation keys. Only known keys are shown; anything else becomes the
// generic "invalid value" message, so a new or misspelled server key never shows raw text to the user.
const fieldMessages: Readonly<Record<string, string>> = {
  [serverMessageKeys.required]: "validation.required",
  [serverMessageKeys.minLength]: "validation.minLength",
  [serverMessageKeys.maxLength]: "validation.maxLength",
  [serverMessageKeys.email]: "validation.email",
  [serverMessageKeys.ice]: "validation.ice",
  [serverMessageKeys.countryCode]: "validation.countryCode",
  [serverMessageKeys.duplicateCode]: "crm:accounts.errors.codeDuplicate",
};

// Parameters each message interpolates; other parameters from the server are dropped.
const allowedParams = new Set(["min", "max"]);

/** Translation of one field error (server or client validation), for `Field`. */
export function toFieldError(error: ProblemFieldError): FieldError {
  const key = Object.hasOwn(fieldMessages, error.messageKey)
    ? fieldMessages[error.messageKey]
    : undefined;
  if (key === undefined) return { key: "validation.invalid" };
  const values = Object.fromEntries(
    Object.entries(error.params ?? {}).filter(([name]) => allowedParams.has(name)),
  );
  return Object.keys(values).length > 0 ? { key, values } : { key };
}
