import { describe, expect, it } from "vitest";
import {
  accountRules,
  accountSearchError,
  accountSearchMax,
  emptyAccountDraft,
  toCreateAccountRequest,
  validateAccountDraft,
  type AccountDraft,
} from "./account-rules";
import { countryCodes, isCountryCode } from "./countries";

const draft = (values: Partial<AccountDraft>): AccountDraft => ({
  ...emptyAccountDraft,
  name: "Sahara Emballages SA",
  ...values,
});
const errorsOf = (values: Partial<AccountDraft>) => validateAccountDraft(draft(values));

// M1 §3 (D-10): name 2–200, code ≤ 30, ICE exactly 15 digits as text, email ≤ 254 and valid, phone ≤ 30,
// city ≤ 100, country ISO 3166-1 alpha-2 (default MA).
describe("account search length", () => {
  it("allows 100 code points of the composed text, without the spaces around it", () => {
    for (const character of ["x", "\u{20000}", "e\u0301"]) {
      expect(accountSearchError(` ${character.repeat(accountSearchMax)} `)).toBeUndefined();
      expect(accountSearchError(character.repeat(accountSearchMax + 1))).toEqual({
        field: "search",
        messageKey: "validation.max_length",
        params: { max: 100 },
      });
    }
  });
});

describe("account rules (M1 §3)", () => {
  it("accepts a minimal valid draft with the default country MA", () => {
    expect(emptyAccountDraft.countryCode).toBe("MA");
    expect(errorsOf({})).toEqual([]);
  });

  it.each([
    ["", "validation.required", undefined],
    ["   ", "validation.required", undefined],
    ["A", "validation.min_length", { min: 2 }],
    [" A ", "validation.min_length", { min: 2 }],
    ["x".repeat(201), "validation.max_length", { max: 200 }],
  ])("name %j → %s", (name, messageKey, params) => {
    expect(errorsOf({ name })).toEqual([
      { field: "name", messageKey, ...(params ? { params } : {}) },
    ]);
  });

  it("accepts names of exactly 2 and 200 characters", () => {
    expect(errorsOf({ name: "AB" })).toEqual([]);
    expect(errorsOf({ name: "x".repeat(200) })).toEqual([]);
  });

  it("limits the code to 30 characters", () => {
    expect(errorsOf({ code: "C".repeat(30) })).toEqual([]);
    expect(errorsOf({ code: "C".repeat(31) })).toEqual([
      { field: "code", messageKey: "validation.max_length", params: { max: 30 } },
    ]);
  });

  it.each(["000000000000001", "123456789012345"])("accepts the ICE %s", (ice) => {
    expect(errorsOf({ ice })).toEqual([]);
  });

  it.each([
    "12345678901234",
    "1234567890123456",
    "12345678901234a",
    "123 456 789 012 345",
    "١٢٣٤٥٦٧٨٩٠١٢٣٤٥",
  ])("rejects the ICE %j (exactly 15 digits)", (ice) => {
    expect(errorsOf({ ice })).toEqual([{ field: "ice", messageKey: "validation.ice" }]);
  });

  it("keeps the ICE as text with its leading zeros", () => {
    expect(toCreateAccountRequest(draft({ ice: "000000000000001" })).ice).toBe("000000000000001");
  });

  it("checks the e-mail format and its 254-character limit", () => {
    expect(errorsOf({ email: "contact@exemple.ma" })).toEqual([]);
    expect(errorsOf({ email: "contact@exemple" })).toEqual([
      { field: "email", messageKey: "validation.email" },
    ]);
    expect(errorsOf({ email: "a b@exemple.ma" })).toEqual([
      { field: "email", messageKey: "validation.email" },
    ]);
    const local = "a".repeat(64);
    const longest = `${local}@${"d".repeat(254 - local.length - 5)}.com`;
    expect(longest).toHaveLength(254);
    expect(errorsOf({ email: longest })).toEqual([]);
    expect(errorsOf({ email: `a${longest}` })).toEqual([
      { field: "email", messageKey: "validation.max_length", params: { max: 254 } },
    ]);
  });

  it("limits the phone to 30 and the city to 100 characters", () => {
    expect(errorsOf({ phone: "1".repeat(30), city: "c".repeat(100) })).toEqual([]);
    expect(errorsOf({ phone: "1".repeat(31), city: "c".repeat(101) })).toEqual([
      { field: "phone", messageKey: "validation.max_length", params: { max: 30 } },
      { field: "city", messageKey: "validation.max_length", params: { max: 100 } },
    ]);
  });

  it.each(["XX", "xx", "MAR", "M", "FX", "UK", "XK"])(
    "rejects the country code %j",
    (countryCode) => {
      expect(errorsOf({ countryCode })).toEqual([
        { field: "countryCode", messageKey: "validation.country_code" },
      ]);
    },
  );

  // As the server (Normalize): trimmed, upper-cased, the default when blank.
  it.each([
    ["ma", "MA"],
    [" eh ", "EH"],
    ["it", "IT"],
    ["", "MA"],
    ["   ", "MA"],
  ])("normalises the country code %j to %s", (countryCode, sent) => {
    expect(errorsOf({ countryCode })).toEqual([]);
    expect(toCreateAccountRequest(draft({ countryCode })).countryCode).toBe(sent);
  });

  it("knows the 249 assigned ISO 3166-1 alpha-2 codes, without duplicates", () => {
    expect(countryCodes).toHaveLength(249);
    expect(new Set(countryCodes).size).toBe(249);
    expect(countryCodes.every((code) => /^[A-Z]{2}$/.test(code))).toBe(true);
    expect(isCountryCode("MA")).toBe(true);
    expect(isCountryCode("FR")).toBe(true);
  });

  it("reports errors in form order", () => {
    expect(
      errorsOf({ name: "", ice: "1", email: "x", countryCode: "XX" }).map((error) => error.field),
    ).toEqual(["name", "ice", "email", "countryCode"]);
  });

  it("builds the request: trimmed text, empty optional fields omitted, no company", () => {
    expect(
      toCreateAccountRequest(
        draft({ name: "  Sahara Emballages SA ", code: " ", city: " Fès ", countryCode: "FR" }),
      ),
    ).toEqual({ name: "Sahara Emballages SA", city: "Fès", countryCode: "FR" });
    expect(accountRules.defaultCountryCode).toBe("MA");
  });
});
