import { serverMessageKeys, type CreateAccountRequest, type ProblemFieldError } from "./contract";
import { isCountryCode } from "./countries";

/** Account field rules, exactly as approved in M1 §3 (D-10). Lengths are UTF-16 code units, as in .NET. */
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

const icePattern = /^\d{15}$/;
// Deliberately permissive (one @, no spaces, a dot in the domain); the server has the final word.
const emailPattern = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

/** The §3 e-mail rule (length and shape), as checked by the create form. */
export function isValidEmail(value: string): boolean {
  return value.length <= accountRules.email.max && emailPattern.test(value);
}

function maxLength(field: AccountField, value: string, max: number): ProblemFieldError[] {
  return value.length > max
    ? [{ field, messageKey: serverMessageKeys.maxLength, params: { max } }]
    : [];
}

/**
 * Checks a draft against the §3 rules. Returns field errors in the same shape as the server's problem
 * details (field path + message key + parameters), in form order; empty when valid.
 */
export function validateAccountDraft(draft: AccountDraft): ProblemFieldError[] {
  const name = draft.name.trim();
  const code = draft.code.trim();
  const ice = draft.ice.trim();
  const email = draft.email.trim();
  const errors: ProblemFieldError[] = [];

  if (name.length === 0) {
    errors.push({ field: "name", messageKey: serverMessageKeys.required });
  } else if (name.length < accountRules.name.min) {
    errors.push({
      field: "name",
      messageKey: serverMessageKeys.minLength,
      params: { min: accountRules.name.min },
    });
  } else {
    errors.push(...maxLength("name", name, accountRules.name.max));
  }
  errors.push(...maxLength("code", code, accountRules.code.max));
  if (ice.length > 0 && !icePattern.test(ice)) {
    errors.push({ field: "ice", messageKey: serverMessageKeys.ice });
  }
  if (email.length > accountRules.email.max) {
    errors.push(...maxLength("email", email, accountRules.email.max));
  } else if (email.length > 0 && !emailPattern.test(email)) {
    errors.push({ field: "email", messageKey: serverMessageKeys.email });
  }
  errors.push(...maxLength("phone", draft.phone.trim(), accountRules.phone.max));
  errors.push(...maxLength("city", draft.city.trim(), accountRules.city.max));
  if (!isCountryCode(draft.countryCode)) {
    errors.push({ field: "countryCode", messageKey: serverMessageKeys.countryCode });
  }
  return errors;
}

/** The request body for a valid draft: trimmed text, empty optional fields omitted. */
export function toCreateAccountRequest(draft: AccountDraft): CreateAccountRequest {
  const optional = (value: string) => {
    const trimmed = value.trim();
    return trimmed.length > 0 ? trimmed : undefined;
  };
  const code = optional(draft.code);
  const ice = optional(draft.ice);
  const email = optional(draft.email);
  const phone = optional(draft.phone);
  const city = optional(draft.city);
  return {
    name: draft.name.trim(),
    ...(code === undefined ? {} : { code }),
    ...(ice === undefined ? {} : { ice }),
    ...(email === undefined ? {} : { email }),
    ...(phone === undefined ? {} : { phone }),
    ...(city === undefined ? {} : { city }),
    countryCode: draft.countryCode,
  };
}
