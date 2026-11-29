import { describe, expect, it } from "vitest";
import { defaultLocale, isSupportedLocale, supportedLocales, textDirection } from "./locale";

describe("i18n locales", () => {
  it("defaults to French", () => {
    expect(defaultLocale).toBe("fr");
  });

  it("supports exactly French, English and Arabic", () => {
    expect([...supportedLocales]).toEqual(["fr", "en", "ar"]);
    expect(isSupportedLocale("ar")).toBe(true);
    expect(isSupportedLocale("de")).toBe(false);
    expect(isSupportedLocale("FR")).toBe(false);
  });

  it("renders Arabic right-to-left and the others left-to-right", () => {
    expect(textDirection("ar")).toBe("rtl");
    expect(textDirection("fr")).toBe("ltr");
    expect(textDirection("en")).toBe("ltr");
  });
});
