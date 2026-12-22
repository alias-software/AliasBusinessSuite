// Field error translation (review F-R2-2): a length message without a numeric bound must never show a raw key.
import { createI18n, type Locale } from "@alias/i18n";
import { describe, expect, it } from "vitest";
import { crmResources } from "./i18n";
import { toFieldError } from "./messages";

describe("toFieldError", () => {
  it("passes a numeric bound as the plural count", () => {
    expect(
      toFieldError({ field: "name", messageKey: "validation.minLength", params: { min: 2 } }),
    ).toEqual({ key: "validation.minLength", values: { min: 2, count: 2 } });
    expect(
      toFieldError({
        field: "code",
        messageKey: "validation.maxLength",
        params: { max: 30, extra: "x" },
      }),
    ).toEqual({ key: "validation.maxLength", values: { max: 30, count: 30 } });
  });

  it("converts a finite numeric string bound to a number", () => {
    expect(
      toFieldError({ field: "name", messageKey: "validation.minLength", params: { min: "2" } }),
    ).toEqual({ key: "validation.minLength", values: { min: 2, count: 2 } });
    expect(
      toFieldError({ field: "city", messageKey: "validation.maxLength", params: { max: " 100 " } }),
    ).toEqual({ key: "validation.maxLength", values: { max: 100, count: 100 } });
  });

  it.each([
    ["no params", undefined],
    ["empty params", {}],
    ["the other bound only", { max: 2 }],
    ["a non-numeric string", { min: "two" }],
    ["an empty string", { min: "" }],
    ["an infinite string", { min: "Infinity" }],
  ])("shows the generic message for a length error with %s", (_label, params) => {
    expect(
      toFieldError({
        field: "name",
        messageKey: "validation.minLength",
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
        messageKey: "validation.minLength",
        ...(params ? { params } : {}),
      });
      const text = i18n.t(error.key, { ns: "common", ...error.values });
      expect(text).not.toMatch(/validation\./);
    }
  });
});
