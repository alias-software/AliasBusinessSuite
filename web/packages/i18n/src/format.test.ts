import { describe, expect, it } from "vitest";
import { formatAmount, formatCurrency, formatDate, formatDateTime, formatNumber } from "./format";
import { intlLocale, type Locale } from "./locale";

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

describe("formatAmount (owner decisions D-26, D-28: 4.862.300 MAD; en 4,862,300 MAD)", () => {
  it("groups thousands with a dot and puts the currency code after, without decimals for whole amounts", () => {
    expect(formatAmount(4862300)).toBe("4.862.300 MAD");
    expect(formatAmount(612400)).toBe("612.400 MAD");
    expect(formatAmount(1234)).toBe("1.234 MAD");
    expect(formatAmount(999)).toBe("999 MAD");
    expect(formatAmount(0)).toBe("0 MAD");
  });

  it("shows two decimals after a comma only when the amount has a fractional part", () => {
    expect(formatAmount(4862300.5)).toBe("4.862.300,50 MAD");
    expect(formatAmount(1234.05)).toBe("1.234,05 MAD");
    expect(formatAmount(0.29)).toBe("0,29 MAD");
    // Rounded to the centime first: no ",00" and no spurious decimals.
    expect(formatAmount(1234.004)).toBe("1.234 MAD");
    expect(formatAmount(1234.999)).toBe("1.235 MAD");
  });

  it("formats negative amounts with a leading minus, and never prints -0", () => {
    expect(formatAmount(-1500)).toBe("-1.500 MAD");
    expect(formatAmount(-1500.5)).toBe("-1.500,50 MAD");
    expect(formatAmount(-0.001)).toBe("0 MAD");
  });

  it("accepts another ISO 4217 code and rejects invalid input", () => {
    expect(formatAmount(1250, "EUR")).toBe("1.250 EUR");
    expect(() => formatAmount(Number.NaN)).toThrow(RangeError);
    expect(() => formatAmount(Number.POSITIVE_INFINITY)).toThrow(RangeError);
    expect(() => formatAmount(10, "mad")).toThrow(RangeError);
  });

  it("uses Latin digits and ASCII separators only", () => {
    expect(formatAmount(4862300.5)).toMatch(/^[0-9.,]+ MAD$/);
    expect(formatAmount(4862300.5)).not.toMatch(arabicIndicDigits);
  });

  it("does not depend on the ICU grouping data of the runtime (large values)", () => {
    expect(formatAmount(1234567890123)).toBe("1.234.567.890.123 MAD");
  });

  it("uses locale separators with the ISO code after, Latin digits (D-28)", () => {
    expect(formatAmount(4862300.5, "MAD", "fr")).toBe("4.862.300,50 MAD");
    expect(formatAmount(4862300, "MAD", "fr")).toBe("4.862.300 MAD");
    expect(formatAmount(4862300.5, "MAD", "ar")).toBe("4.862.300,50 MAD");
    expect(formatAmount(4862300, "MAD", "ar")).toBe("4.862.300 MAD");
    expect(formatAmount(4862300.5, "MAD", "en")).toBe("4,862,300.50 MAD");
    expect(formatAmount(4862300, "MAD", "en")).toBe("4,862,300 MAD");
    expect(formatAmount(-1500.5, "MAD", "en")).toBe("-1,500.50 MAD");
    // French by default.
    expect(formatAmount(1234)).toBe(formatAmount(1234, "MAD", "fr"));
  });

  it("rejects an unsupported locale at runtime (review R4-N3)", () => {
    expect(() => formatAmount(1, "MAD", "de" as Locale)).toThrow(RangeError);
    expect(() => formatAmount(1, "MAD", "toString" as Locale)).toThrow(RangeError);
  });

  it("pins the half-centime behaviour: inputs must already be rounded to the centime", () => {
    // Rounding is Math.round(|amount| × 100) in binary floating point: 0.005 × 100 = 0.5 rounds up,
    // 1.005 × 100 = 100.49999999999999 rounds down, 2.675 × 100 = 267.5 rounds up.
    expect(formatAmount(0.005)).toBe("0,01 MAD");
    expect(formatAmount(1.005)).toBe("1 MAD");
    expect(formatAmount(2.675)).toBe("2,68 MAD");
  });

  it("rejects amounts too large to count in centimes", () => {
    expect(() => formatAmount(1e307)).toThrow(RangeError);
    expect(() => formatAmount(-Number.MAX_VALUE)).toThrow(RangeError);
  });
});

describe("formatAmount with a decimal string of the API (TD-06)", () => {
  it.each([
    ["4862300.5000", "4.862.300,50 MAD", "4,862,300.50 MAD"],
    ["4862300", "4.862.300 MAD", "4,862,300 MAD"],
    ["1234.0500", "1.234,05 MAD", "1,234.05 MAD"],
    ["999", "999 MAD", "999 MAD"],
    ["0", "0 MAD", "0 MAD"],
    ["0.29", "0,29 MAD", "0.29 MAD"],
    ["-1500.5", "-1.500,50 MAD", "-1,500.50 MAD"],
    ["0012.50", "12,50 MAD", "12.50 MAD"],
  ])("formats %s", (amount, french, english) => {
    expect(formatAmount(amount)).toBe(french);
    expect(formatAmount(amount, "MAD", "ar")).toBe(french);
    expect(formatAmount(amount, "MAD", "en")).toBe(english);
  });

  it("keeps every digit of the largest numeric(19,4), which a JavaScript number cannot hold", () => {
    expect(formatAmount("999999999999999.9900")).toBe("999.999.999.999.999,99 MAD");
    expect(formatAmount("900719925474099.33")).toBe("900.719.925.474.099,33 MAD");
    expect(formatAmount("123456789012345678901234567890.12")).toBe(
      "123.456.789.012.345.678.901.234.567.890,12 MAD",
    );
  });

  it("rounds half a hundredth away from zero, exactly", () => {
    // As a number, 1.005 is slightly less than 1.005 and gives "1 MAD" (see the number test above).
    expect(formatAmount("1.005")).toBe("1,01 MAD");
    expect(formatAmount("-1.005")).toBe("-1,01 MAD");
    expect(formatAmount("1.0049")).toBe("1 MAD");
    expect(formatAmount("999.9950")).toBe("1.000 MAD");
    expect(formatAmount("-0.0049")).toBe("0 MAD");
    expect(formatAmount("-0")).toBe("0 MAD");
  });

  it.each([
    "",
    " ",
    "1,5",
    "1e5",
    "+5",
    "--5",
    ".5",
    "5.",
    " 5",
    "5 ",
    "0x10",
    "1.2.3",
    "NaN",
    "٥",
  ])("rejects %j", (amount) => {
    expect(() => formatAmount(amount)).toThrow(RangeError);
  });

  it("checks the currency and the locale as for a number", () => {
    expect(() => formatAmount("10", "mad")).toThrow(RangeError);
    expect(() => formatAmount("1", "MAD", "de" as Locale)).toThrow(RangeError);
    expect(formatAmount("1250", "EUR")).toBe("1.250 EUR");
  });
});
