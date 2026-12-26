// Field error translation (review F-R2-2): a length message without a numeric bound must never show a raw key.
import { ApiError } from "@alias/api-client";
import { createI18n, type Locale } from "@alias/i18n";
import { describe, expect, it } from "vitest";
import { crmResources } from "./i18n";
import { requestMessageKey, toFieldError } from "./messages";
import { problemMessageKey } from "./problems";

describe("toFieldError", () => {
  it("passes a numeric bound as the plural count", () => {
    expect(
      toFieldError({ field: "name", messageKey: "validation.min_length", params: { min: 2 } }),
    ).toEqual({ key: "validation.minLength", values: { min: 2, count: 2 } });
    expect(
      toFieldError({
        field: "code",
        messageKey: "validation.max_length",
        params: { max: 30, extra: "x" },
      }),
    ).toEqual({ key: "validation.maxLength", values: { max: 30, count: 30 } });
  });

  it("converts a finite numeric string bound to a number", () => {
    expect(
      toFieldError({ field: "name", messageKey: "validation.min_length", params: { min: "2" } }),
    ).toEqual({ key: "validation.minLength", values: { min: 2, count: 2 } });
    expect(
      toFieldError({
        field: "city",
        messageKey: "validation.max_length",
        params: { max: " 100 " },
      }),
    ).toEqual({ key: "validation.maxLength", values: { max: 100, count: 100 } });
  });

  it("accepts zero as a bound (N-3)", () => {
    expect(
      toFieldError({ field: "code", messageKey: "validation.max_length", params: { max: "0" } }),
    ).toEqual({ key: "validation.maxLength", values: { max: 0, count: 0 } });
    expect(
      toFieldError({ field: "code", messageKey: "validation.min_length", params: { min: 0 } }),
    ).toEqual({ key: "validation.minLength", values: { min: 0, count: 0 } });
  });

  it.each([
    ["no params", undefined],
    ["empty params", {}],
    ["the other bound only", { max: 2 }],
    ["a non-numeric string", { min: "two" }],
    ["an empty string", { min: "" }],
    ["an infinite string", { min: "Infinity" }],
    // Review round 4 N-3: a bound is a non-negative integer, in a number or a decimal-digit string.
    ["a hexadecimal string", { min: "0x10" }],
    ["an exponent string", { min: "1e2" }],
    ["a negative number", { min: -2 }],
    ["a negative string", { min: "-2" }],
    ["a fraction", { min: 2.5 }],
    ["a fraction string", { min: "2.5" }],
    ["a binary string", { min: "0b11" }],
    ["a signed string", { min: "+2" }],
    ["an unsafe integer", { min: 2 ** 53 }],
  ])("shows the generic message for a length error with %s", (_label, params) => {
    expect(
      toFieldError({
        field: "name",
        messageKey: "validation.min_length",
        ...(params ? { params } : {}),
      }),
    ).toEqual({ key: "validation.invalid" });
  });

  it("drops parameters of messages without interpolation, and maps unknown keys to the generic message", () => {
    expect(
      toFieldError({ field: "ice", messageKey: "validation.ice", params: { min: 15 } }),
    ).toEqual({
      key: "validation.ice",
    });
    expect(toFieldError({ field: "ice", messageKey: "validation.unknown_rule" })).toEqual({
      key: "validation.invalid",
    });
  });

  it.each<Locale>(["fr", "en", "ar"])("never renders a raw key in %s", (locale) => {
    const i18n = createI18n({ locale, resources: [crmResources] });
    for (const params of [undefined, { min: "x" }, { min: "2" }]) {
      const error = toFieldError({
        field: "name",
        messageKey: "validation.min_length",
        ...(params ? { params } : {}),
      });
      const text = i18n.t(error.key, { ns: "common", ...error.values });
      expect(text).not.toMatch(/validation\./);
    }
  });
});

describe("server keys about the request (T09b)", () => {
  const keys = [
    "validation.page",
    "validation.invalid_characters",
    "validation.malformed_body",
    "validation.idempotency_key",
  ];

  it.each<Locale>(["fr", "en", "ar"])("have a message of their own in %s", (locale) => {
    const i18n = createI18n({ locale, resources: [crmResources] });
    const texts = keys.map((key) => {
      const translation = requestMessageKey([key]);
      if (translation === undefined) throw new Error(`${key} is not mapped`);
      expect(i18n.exists(translation, { lng: locale, fallbackLng: [] })).toBe(true);
      return i18n.t(translation, { ns: "crm" });
    });
    expect(new Set(texts).size).toBe(keys.length);
  });

  it("explain a validation failure, from the problem's key or from a field that no form shows", () => {
    const type = "/problems/validation-failed";
    const keyOf = (problem: object) =>
      problemMessageKey(new ApiError("validation", { status: 400, problem: { type, ...problem } }));
    expect(keyOf({ messageKey: "validation.malformed_body" })).toBe(
      "common:validation.malformedBody",
    );
    expect(
      keyOf({
        messageKey: "validation.failed",
        errors: [{ field: "Idempotency-Key", messageKey: "validation.idempotency_key" }],
      }),
    ).toBe("common:validation.idempotencyKey");
    expect(keyOf({ messageKey: "validation.failed" })).toBe("problems.validation");
  });

  it("show an invalid character on its field", () => {
    expect(toFieldError({ field: "name", messageKey: "validation.invalid_characters" })).toEqual({
      key: "validation.invalidCharacters",
    });
  });
});
