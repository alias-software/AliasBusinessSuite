import { describe, expect, it } from "vitest";
import { isolateText } from "./bidi";
import { createI18n } from "./createI18n";

const arabic = "\u0634\u0631\u0643\u0629 \u0627\u0644\u0623\u0637\u0644\u0633";

describe("isolateText", () => {
  it.each(["Atlas SARL", arabic, "", "\u200Fa"])("wraps %j in one isolate, unchanged", (value) => {
    expect(isolateText(value)).toBe(`\u2068${value}\u2069`);
  });

  it("removes embeddings, overrides and isolates, so the value cannot leave the isolation", () => {
    expect(isolateText("A\u2069\u202EB\u202C\u2066C\u2068")).toBe("\u2068ABC\u2069");
  });

  it("turns paragraph separators, which end every isolate, into one space", () => {
    expect(isolateText("A\r\nB\u2029C\u0085D")).toBe("\u2068A B C D\u2069");
  });

  it("leaves the translation around the value intact", () => {
    const i18n = createI18n({
      locale: "fr",
      resources: [
        {
          fr: { demo: { created: "Compte \u00AB {{name}} \u00BB cr\u00E9\u00E9" } },
          en: { demo: { created: "Account {{name}} created" } },
          ar: { demo: { created: "{{name}}" } },
        },
      ],
    });
    expect(i18n.t("demo:created", { name: isolateText(arabic) })).toBe(
      `Compte \u00AB \u2068${arabic}\u2069 \u00BB cr\u00E9\u00E9`,
    );
  });
});
