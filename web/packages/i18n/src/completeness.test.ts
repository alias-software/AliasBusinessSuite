import { describe, expect, it } from "vitest";
import { checkBundle } from "../scripts/i18n-completeness.mjs";

const complete = {
  fr: { common: { a: "Un", nested: { b: "Bonjour {{name}}" } } },
  en: { common: { a: "One", nested: { b: "Hello {{name}}" } } },
  ar: { common: { a: "واحد", nested: { b: "مرحبا {{name}}" } } },
};

describe("i18n completeness gate", () => {
  it("passes a complete bundle", () => {
    const result = checkBundle(complete, "test");
    expect(result.problems).toEqual([]);
    expect(result.keyCount).toBe(2);
    expect(result.namespaces).toEqual(["common"]);
  });

  it("fails on a key missing in one locale", () => {
    const bundle = { ...complete, ar: { common: { a: "واحد", nested: {} } } };
    expect(checkBundle(bundle, "test").problems).toEqual([
      'test: "common:nested.b" is missing in ar',
    ]);
  });

  it("fails on a missing locale or namespace file", () => {
    expect(checkBundle({ fr: complete.fr, en: complete.en }, "t").problems).toContain(
      't: locale "ar" is missing',
    );
    const bundle = { ...complete, en: {} };
    expect(checkBundle(bundle, "t").problems).toContain("t: en/common.json is missing");
  });

  it("fails on an unexpected locale, empty or non-string values", () => {
    const problems = checkBundle(
      { ...complete, de: { common: {} }, en: { common: { a: " ", nested: { b: 3 } } } },
      "t",
    ).problems;
    expect(problems).toContain('t: unexpected locale "de"');
    expect(problems).toContain('t en/common: "a" is empty');
    expect(problems.some((p) => p.includes('"nested.b" must be a string'))).toBe(true);
  });

  it("fails when interpolation variables differ from French", () => {
    const bundle = { ...complete, en: { common: { a: "One", nested: { b: "Hello {{user}}" } } } };
    expect(checkBundle(bundle, "t").problems).toEqual([
      't: "common:nested.b" in en uses {{user}}, French uses {{name}}',
    ]);
  });

  it("requires the plural categories of each locale", () => {
    const fr = {
      items_one: "{{count}} élément",
      items_many: "{{count}} d'éléments",
      items_other: "{{count}} éléments",
    };
    const en = { items_one: "{{count}} item", items_other: "{{count}} items" };
    const ar = { items_one: "عنصر واحد", items_other: "{{count}} عنصر" };
    const problems = checkBundle({ fr: { n: fr }, en: { n: en }, ar: { n: ar } }, "t").problems;
    expect(problems).toEqual(['t: plural "n:items" in ar lacks _zero, _two, _few, _many']);
  });

  it("fails on a namespace file that is not a JSON object", () => {
    const bundle = { ...complete, en: { common: ["not", "an", "object"] } };
    expect(checkBundle(bundle, "t").problems).toContain(
      "t: en/common.json must contain a JSON object",
    );
  });
});
