// Problem type messages (T03 contract alignment): every known slug has a user message in fr, en and ar;
// unknown slugs fall back to the caller's generic text.
import { ApiError, problemTypes, type ProblemTypeName } from "@alias/api-client";
import { createI18n, type Locale } from "@alias/i18n";
import { describe, expect, it } from "vitest";
import { crmResources } from "./i18n";
import { problemMessageKey } from "./problems";

const names = Object.keys(problemTypes) as ProblemTypeName[];

describe("problemMessageKey", () => {
  it.each(names)("maps the slug of %s by the last segment of type", (name) => {
    const error = new ApiError("server", {
      status: 400,
      problem: { type: `/problems/${problemTypes[name]}` },
    });
    expect(problemMessageKey(error)).toBe(`problems.${name}`);
  });

  it("has no message for an unknown slug, no type or a network error", () => {
    expect(
      problemMessageKey(new ApiError("validation", { problem: { type: "/problems/new-thing" } })),
    ).toBeUndefined();
    expect(problemMessageKey(new ApiError("server", { status: 500, problem: {} }))).toBeUndefined();
    expect(problemMessageKey(new ApiError("network"))).toBeUndefined();
  });

  it.each<Locale>(["fr", "en", "ar"])("has a translated message for every slug in %s", (locale) => {
    const i18n = createI18n({ locale, resources: [crmResources] });
    const texts = new Set<string>();
    for (const name of names) {
      const key = `problems.${name}`;
      expect(i18n.exists(key, { ns: "crm", lng: locale, fallbackLng: [] })).toBe(true);
      const text = i18n.t(key, { ns: "crm" });
      expect(text).not.toMatch(/problems\./);
      texts.add(text);
    }
    expect(texts.size).toBe(names.length);
  });
});
