import { describe, expect, it } from "vitest";
import { formatCurrency, formatDate, formatDateTime, formatNumber } from "./format";
import { intlLocale } from "./locale";

const arabicIndicDigits = /[٠-٩]/;
const latinDigits = /[0-9]/;

describe("intlLocale", () => {
  it("maps UI locales to the ADR-0009 Intl locales with an explicit numbering system", () => {
    expect(intlLocale("fr")).toBe("fr-MA-u-nu-latn");
    expect(intlLocale("en")).toBe("en-u-nu-latn");
    expect(intlLocale("ar")).toBe("ar-MA-u-nu-latn");
    expect(intlLocale("ar", "arab")).toBe("ar-MA-u-nu-arab");
    // Arabic-Indic digits are only an option for the Arabic UI.
    expect(intlLocale("fr", "arab")).toBe("fr-MA-u-nu-latn");
  });
});

describe("formatNumber", () => {
  it("uses the locale separators", () => {
    expect(formatNumber(1234.5, "en")).toBe("1,234.5");
    expect(formatNumber(1234.5, "fr")).toMatch(/^1\D234,5$/);
  });

  it("uses Latin digits in Arabic by default and Arabic-Indic digits on request", () => {
    const latin = formatNumber(1234.5, "ar");
    expect(latin).toMatch(latinDigits);
    expect(latin).not.toMatch(arabicIndicDigits);
    expect(formatNumber(1234.5, "ar", { digits: "arab" })).toMatch(arabicIndicDigits);
  });
});

describe("formatCurrency", () => {
  it("formats Moroccan dirham by default", () => {
    expect(formatCurrency(1234.5, "en")).toBe(
      new Intl.NumberFormat("en", { style: "currency", currency: "MAD" }).format(1234.5),
    );
    expect(formatCurrency(1234.5, "fr")).toMatch(/1\D234,50\s?MAD/);
    const arabic = formatCurrency(1234.5, "ar");
    expect(arabic).toContain("د.م.");
    expect(arabic).not.toMatch(arabicIndicDigits);
  });

  it("accepts another ISO 4217 currency", () => {
    expect(formatCurrency(10, "en", "EUR")).toBe("€10.00");
  });
});

describe("formatDate", () => {
  const instant = "2026-11-28T10:05:00Z";

  it("formats dates per locale", () => {
    expect(formatDate(instant, "en", { dateStyle: "medium", timeZone: "UTC" })).toBe(
      "Nov 28, 2026",
    );
    expect(formatDate(instant, "fr", { dateStyle: "medium", timeZone: "UTC" })).toBe(
      "28 nov. 2026",
    );
    const arabic = formatDate(instant, "ar", { dateStyle: "short", timeZone: "UTC" });
    expect(arabic).toMatch(/28/);
    expect(arabic).not.toMatch(arabicIndicDigits);
  });

  it("formats date and time", () => {
    expect(
      formatDateTime(instant, "en", { dateStyle: "medium", timeStyle: "short", timeZone: "UTC" }),
    ).toMatch(/Nov 28, 2026.*10:05/);
  });

  it("keeps the default style when only digits or timeZone is given (review M-2)", () => {
    expect(formatDate(instant, "en", { timeZone: "UTC" })).toBe("Nov 28, 2026");
    expect(formatDate(instant, "ar", { digits: "arab", timeZone: "UTC" })).toMatch(/[٠-٩]/);
    expect(formatDate(instant, "ar", { digits: "arab", timeZone: "UTC" })).toBe(
      formatDate(instant, "ar", { dateStyle: "medium", digits: "arab", timeZone: "UTC" }),
    );
    expect(formatDateTime(instant, "en", { timeZone: "UTC" })).toMatch(/Nov 28, 2026.*10:05/);
  });

  it("uses component options without adding the default style", () => {
    expect(formatDate(instant, "en", { month: "long", year: "numeric", timeZone: "UTC" })).toBe(
      "November 2026",
    );
  });

  it("formats date-only strings in UTC so they never shift by a day (review L-5)", () => {
    expect(formatDate("2026-11-28", "en")).toBe("Nov 28, 2026");
    expect(formatDate("2026-11-28", "fr")).toBe(
      formatDate("2026-11-28T00:00:00Z", "fr", { timeZone: "UTC" }),
    );
    // An explicit time zone is respected.
    expect(formatDate("2026-11-28", "en", { timeZone: "America/New_York" })).toBe("Nov 27, 2026");
  });

  it("rejects invalid dates instead of printing 'Invalid Date'", () => {
    expect(() => formatDate("not a date", "fr")).toThrow(RangeError);
  });
});
