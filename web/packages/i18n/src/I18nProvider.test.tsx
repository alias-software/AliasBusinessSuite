import { act, cleanup, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { useFormatters, useLocale } from "./context";
import { createI18n } from "./createI18n";
import { I18nProvider } from "./I18nProvider";
import { useTranslation } from "react-i18next";

afterEach(() => {
  cleanup();
  document.documentElement.lang = "";
  document.documentElement.dir = "";
});

function Probe() {
  const { t } = useTranslation("common");
  const { locale, direction, setLocale } = useLocale();
  const format = useFormatters();
  return (
    <div>
      <p data-testid="label">{t("locale.label")}</p>
      <p data-testid="state">{`${locale}/${direction}`}</p>
      <p data-testid="amount">{format.currency(1500)}</p>
      <p data-testid="display-amount">{format.amount(4862300.5)}</p>
      <button type="button" onClick={() => void setLocale("ar")}>
        ar
      </button>
    </div>
  );
}

describe("I18nProvider", () => {
  it("starts in French and sets <html lang dir>", () => {
    render(
      <I18nProvider i18n={createI18n()}>
        <Probe />
      </I18nProvider>,
    );

    expect(screen.getByTestId("label").textContent).toBe("Langue");
    expect(screen.getByTestId("state").textContent).toBe("fr/ltr");
    expect(screen.getByTestId("amount").textContent).toMatch(/MAD/);
    expect(screen.getByTestId("display-amount").textContent).toBe("4.862.300,50 MAD");
    expect(document.documentElement.lang).toBe("fr");
    expect(document.documentElement.dir).toBe("ltr");
  });

  it("switches to Arabic right-to-left", async () => {
    render(
      <I18nProvider i18n={createI18n()}>
        <Probe />
      </I18nProvider>,
    );

    await act(async () => {
      screen.getByRole("button", { name: "ar" }).click();
      await Promise.resolve();
    });

    expect(screen.getByTestId("label").textContent).toBe("اللغة");
    expect(screen.getByTestId("state").textContent).toBe("ar/rtl");
    expect(screen.getByTestId("amount").textContent).toContain("د.م.");
    // Owner decisions D-26/D-28: Latin digits and "MAD" after the amount in Arabic, French separators.
    expect(screen.getByTestId("display-amount").textContent).toBe("4.862.300,50 MAD");
    expect(document.documentElement.lang).toBe("ar");
    expect(document.documentElement.dir).toBe("rtl");
  });

  it("formats amounts with English separators in English (D-28)", async () => {
    const i18n = createI18n();
    render(
      <I18nProvider i18n={i18n}>
        <Probe />
      </I18nProvider>,
    );
    await act(async () => {
      await i18n.changeLanguage("en");
    });
    expect(screen.getByTestId("display-amount").textContent).toBe("4,862,300.50 MAD");
  });

  it("reports keys that are missing in every locale", () => {
    const missing: string[] = [];
    const i18n = createI18n({
      onMissingKey: (locale, namespace, key) => missing.push(`${locale}:${namespace}:${key}`),
    });

    expect(i18n.t("locale.label")).toBe("Langue");
    i18n.t("does.not.exist");

    expect(missing).toEqual(["fr:common:does.not.exist"]);
  });

  it("refuses a namespace defined twice", () => {
    const duplicate = { fr: { common: {} }, en: { common: {} }, ar: { common: {} } };
    expect(() => createI18n({ resources: [duplicate] })).toThrow(/defined twice/);
  });
});
