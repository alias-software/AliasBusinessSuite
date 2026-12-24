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

// Length messages are plural forms (ICU categories, e.g. Arabic two/few/many, review F5): `count` selects one,
// so they need the numeric bound named here. Without it there is no translation to show (review F-R2-2).
const lengthBound: Readonly<Record<string, "min" | "max">> = {
  "validation.minLength": "min",
  "validation.maxLength": "max",
};

/**
 * A length bound: a non-negative safe integer, or a string of decimal digits (`"2"`, `" 100 "`). Hex,
 * exponent, signed, negative and fractional values are undefined (review round 4 N-3).
 */
function lengthBoundValue(value: string | number | undefined): number | undefined {
  const number = typeof value === "string" && /^\s*\d+\s*$/.test(value) ? Number(value) : value;
  return typeof number === "number" && Number.isSafeInteger(number) && number >= 0
    ? number
    : undefined;
}

/** Translation of one field error (server or client validation), for `Field`. */
export function toFieldError(error: ProblemFieldError): FieldError {
  const key = Object.hasOwn(fieldMessages, error.messageKey)
    ? fieldMessages[error.messageKey]
    : undefined;
  if (key === undefined) return { key: "validation.invalid" };
  const bound = Object.hasOwn(lengthBound, key) ? lengthBound[key] : undefined;
  if (bound === undefined) return { key };
  // Only the bound is interpolated; other parameters from the server are dropped.
  const count = lengthBoundValue(error.params?.[bound]);
  if (count === undefined) return { key: "validation.invalid" };
  return { key, values: { [bound]: count, count } };
}
