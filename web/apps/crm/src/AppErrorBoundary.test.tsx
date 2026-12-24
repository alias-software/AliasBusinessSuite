// Review M1/S7: a rendering error shows a localized message and a reload action, never a blank page.
import { demoUsers } from "@alias/api-client/fixtures";
import { createI18n, I18nProvider } from "@alias/i18n";
import { uiResources } from "@alias/ui";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { AppErrorBoundary } from "./AppErrorBoundary";
import { crmResources } from "./i18n";
import { renderApp } from "./test/render";

function Broken(): never {
  throw new Error("synthetic render failure");
}

afterEach(() => {
  vi.restoreAllMocks();
});

describe("AppErrorBoundary", () => {
  it.each([
    [
      "fr",
      "Une erreur inattendue s'est produite",
      "Recharger la page",
      "Erreur inattendue | ALIAS CRM",
    ],
    ["en", "Something unexpected went wrong", "Reload the page", "Unexpected error | ALIAS CRM"],
    ["ar", "حدث خطأ غير متوقع", "إعادة تحميل الصفحة", "خطأ غير متوقع | ALIAS CRM"],
  ] as const)(
    "shows a localized error with a page heading, title and reload action (%s)",
    async (locale, title, reload, documentTitle) => {
      vi.spyOn(console, "error").mockImplementation(() => undefined);
      const onReload = vi.fn();
      const i18n = createI18n({ locale, resources: [uiResources, crmResources] });
      render(
        <I18nProvider i18n={i18n}>
          <AppErrorBoundary onReload={onReload}>
            <Broken />
          </AppErrorBoundary>
        </I18nProvider>,
      );
      expect(screen.getByRole("alert").textContent).toContain(title);
      expect(screen.getByRole("heading", { level: 1, name: title })).toBeTruthy();
      expect(document.title).toBe(documentTitle);
      expect(screen.queryByText(/synthetic render failure/)).toBeNull();
      await userEvent.setup().click(screen.getByRole("button", { name: reload }));
      expect(onReload).toHaveBeenCalledTimes(1);
    },
  );
});

describe("malformed addresses (review M1/S7)", () => {
  it("shows 'page not found' for bad percent-encoding instead of crashing", async () => {
    const { fake } = renderApp({ path: "/accounts/%E0%A4%A", signedInAs: demoUsers.rep });
    expect(await screen.findByRole("heading", { name: "Page introuvable" })).toBeTruthy();
    expect(document.title).toBe("Page introuvable | ALIAS CRM");
    expect(fake.requests.some((request) => request.path.startsWith("/crm/accounts/"))).toBe(false);
  });
});
