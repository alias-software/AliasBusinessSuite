import { serverMessageKeys, type CreateAccountRequest, type ProblemFieldError } from "./contract";
import { isCountryCode } from "./countries";
import {
  countCodePoints,
  hasControlOrInvalidCharacter,
  hasInvalidIdentifierCharacter,
  hasInvalidNameCharacter,
  hasVisibleCharacter,
  removeBidiControls,
  trimText,
} from "./unicode-text";

/**
 * Account field rules of M1 §3 (D-10) and the character rules of D-39, a copy of `Alias.Crm.Accounts.AccountRules`
 * so that the form answers before the request. The server stays the authority. Lengths are Unicode code points.
 */
export const accountRules = {
  name: { min: 2, max: 200 },
  code: { max: 30 },
  /** Exactly 15 digits, kept as text (leading zeros preserved). */
  ice: { length: 15 },
  email: { max: 254 },
  phone: { max: 30 },
  city: { max: 100 },
  defaultCountryCode: "MA",
} as const;

/** Values typed in the create form (all text, untrimmed). */
export interface AccountDraft {
  readonly name: string;
  readonly code: string;
  readonly ice: string;
  readonly email: string;
  readonly phone: string;
  readonly city: string;
  readonly countryCode: string;
}

export type AccountField = keyof AccountDraft;

export const accountFields: readonly AccountField[] = [
  "name",
  "code",
  "ice",
  "email",
  "phone",
  "city",
  "countryCode",
];

export const emptyAccountDraft: AccountDraft = {
  name: "",
  code: "",
  ice: "",
  email: "",
  phone: "",
  city: "",
  countryCode: accountRules.defaultCountryCode,
};

const icePattern = /^[0-9]{15}$/;
// Deliberately permissive (one @, no spaces, a dot in the domain); same pattern as the server.
const emailPattern = /^[^@\s]+@[^@\s]+\.[^@\s]+$/;

/** Maximum length of the accounts search, in code points of the composed (NFC) text, as the server counts it. */
export const accountSearchMax = 100;

/**
 * The length error of a search, in the server's shape, or undefined. Its characters are left to the server, which
 * refuses them with `validation.invalid_characters`.
 */
export function accountSearchError(search: string): ProblemFieldError | undefined {
  return countCodePoints(trimText(search).normalize("NFC")) > accountSearchMax
    ? {
        field: "search",
        messageKey: serverMessageKeys.maxLength,
        params: { max: accountSearchMax },
      }
    : undefined;
}

/** The §3 e-mail rule (characters, length and shape), as checked by the create form. */
export function isValidEmail(value: string): boolean {
  return (
    !hasInvalidIdentifierCharacter(value) &&
    countCodePoints(value) <= accountRules.email.max &&
    emailPattern.test(value)
  );
}

/**
 * The values as the server stores them: trimmed; the phone loses the bidirectional controls that copied numbers
 * carry, then the spaces around it; the country is upper-cased, or the default when blank.
 */
export function normalizeAccountDraft(draft: AccountDraft): AccountDraft {
  const country = trimText(draft.countryCode);
  return {
    name: trimText(draft.name),
    code: trimText(draft.code),
    ice: trimText(draft.ice),
    email: trimText(draft.email),
    phone: trimText(removeBidiControls(draft.phone)),
    city: trimText(draft.city),
    // ASCII only: no other letter is part of a country code, whatever its upper-case form is.
    countryCode:
      country === ""
        ? accountRules.defaultCountryCode
        : country.replace(/[a-z]/g, (letter) => letter.toUpperCase()),
  };
}

/** The character or maximum-length error of a normalised value. */
function textError(
  field: AccountField,
  value: string,
  hasInvalidCharacter: (value: string) => boolean,
  max?: number,
): ProblemFieldError | undefined {
  if (hasInvalidCharacter(value)) {
    return { field, messageKey: serverMessageKeys.invalidCharacters };
  }
  if (max !== undefined && countCodePoints(value) > max) {
    return { field, messageKey: serverMessageKeys.maxLength, params: { max } };
  }
  return undefined;
}

function nameError(name: string): ProblemFieldError | undefined {
  if (!hasVisibleCharacter(name)) return { field: "name", messageKey: serverMessageKeys.required };
  const { min, max } = accountRules.name;
  const error = textError("name", name, hasInvalidNameCharacter, max);
  if (error) return error;
  return countCodePoints(name) < min
    ? { field: "name", messageKey: serverMessageKeys.minLength, params: { min } }
    : undefined;
}

function iceError(ice: string): ProblemFieldError | undefined {
  const error = textError("ice", ice, hasControlOrInvalidCharacter);
  if (error) return error;
  return ice !== "" && !icePattern.test(ice)
    ? { field: "ice", messageKey: serverMessageKeys.ice }
    : undefined;
}

function emailError(email: string): ProblemFieldError | undefined {
  const error = textError("email", email, hasInvalidIdentifierCharacter, accountRules.email.max);
  if (error) return error;
  return email !== "" && !emailPattern.test(email)
    ? { field: "email", messageKey: serverMessageKeys.email }
    : undefined;
}

function countryError(countryCode: string): ProblemFieldError | undefined {
  const error = textError("countryCode", countryCode, hasControlOrInvalidCharacter);
  if (error) return error;
  return isCountryCode(countryCode)
    ? undefined
    : { field: "countryCode", messageKey: serverMessageKeys.countryCode };
}

/**
 * Checks a draft against the rules, after normalisation. Returns field errors in the same shape as the server's
 * problem details (field path + message key + parameters), at most one per field, in form order; empty when valid.
 */
export function validateAccountDraft(draft: AccountDraft): ProblemFieldError[] {
  const { name, code, ice, email, phone, city, countryCode } = normalizeAccountDraft(draft);
  return [
    nameError(name),
    textError("code", code, hasInvalidIdentifierCharacter, accountRules.code.max),
    iceError(ice),
    emailError(email),
    textError("phone", phone, hasInvalidIdentifierCharacter, accountRules.phone.max),
    textError("city", city, hasInvalidNameCharacter, accountRules.city.max),
    countryError(countryCode),
  ].filter((error) => error !== undefined);
}

/** The request body for a valid draft: normalised values, empty optional fields omitted. */
export function toCreateAccountRequest(draft: AccountDraft): CreateAccountRequest {
  const { name, code, ice, email, phone, city, countryCode } = normalizeAccountDraft(draft);
  return {
    name,
    ...(code === "" ? {} : { code }),
    ...(ice === "" ? {} : { ice }),
    ...(email === "" ? {} : { email }),
    ...(phone === "" ? {} : { phone }),
    ...(city === "" ? {} : { city }),
    countryCode,
  };
}
