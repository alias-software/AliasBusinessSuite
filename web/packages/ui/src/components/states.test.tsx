import { act, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { expectNoSeriousA11yViolations } from "../test/axe";
import { renderWithI18n } from "../test/render";
import { Button } from "./Button";
import { EmptyState } from "./EmptyState";
import { ErrorState } from "./ErrorState";
import { OfflineBanner } from "./OfflineBanner";
import { PermissionDenied } from "./PermissionDenied";
import { LoadingState, Skeleton } from "./Skeleton";

function setOnline(online: boolean) {
  Object.defineProperty(window.navigator, "onLine", { configurable: true, get: () => online });
  window.dispatchEvent(new Event(online ? "online" : "offline"));
}

afterEach(() => {
  setOnline(true);
});

describe("loading state", () => {
  it("hides the skeletons from assistive technology and keeps the text (no provider)", async () => {
    const { container } = renderWithI18n(<LoadingState />);
    // Outside an AnnouncerProvider there is no live region: no region inserted together with its text.
    expect(screen.queryByRole("status")).toBeNull();
    expect(container.textContent).toBe("Chargement en cours…");
    expect(container.querySelectorAll("[aria-hidden='true']")).toHaveLength(3);
    await expectNoSeriousA11yViolations();
  });

  it("is translated (Arabic)", () => {
    const { container } = renderWithI18n(<LoadingState lines={1} />, { locale: "ar" });
    expect(container.textContent).toBe("جارٍ التحميل…");
  });

  it("Skeleton is decorative", () => {
    const { container } = renderWithI18n(<Skeleton className="h-4 w-32" />);
    expect(container.firstElementChild?.getAttribute("aria-hidden")).toBe("true");
  });
});

describe("EmptyState", () => {
  it("has a default translated title and description, and an optional action", async () => {
    renderWithI18n(<EmptyState action={<Button>Créer un compte</Button>} />);
    expect(
      screen.getByRole("heading", { level: 2, name: "Aucun élément à afficher" }),
    ).toBeTruthy();
    expect(screen.getByText("Les éléments apparaîtront ici dès qu'ils seront créés.")).toBeTruthy();
    expect(screen.getByRole("button", { name: "Créer un compte" })).toBeTruthy();
    await expectNoSeriousA11yViolations();
  });

  it("accepts a custom title and heading level", () => {
    renderWithI18n(<EmptyState title="Aucun client" headingLevel={3} />, { locale: "en" });
    expect(screen.getByRole("heading", { level: 3, name: "Aucun client" })).toBeTruthy();
  });
});

describe("ErrorState", () => {
  it("is an alert with retry and the support reference", async () => {
    const user = userEvent.setup();
    const onRetry = vi.fn();
    renderWithI18n(<ErrorState onRetry={onRetry} reference="00-4bf92f35-01" />);
    const alert = screen.getByRole("alert");
    expect(alert.textContent).toContain("Impossible d'afficher ce contenu");
    expect(alert.textContent).toContain("Référence de l'erreur : 00-4bf92f35-01");
    await user.tab();
    await user.keyboard("{Enter}");
    expect(onRetry).toHaveBeenCalledOnce();
    await expectNoSeriousA11yViolations();
  });

  it("shows a busy retry button and translates (English)", () => {
    renderWithI18n(<ErrorState onRetry={vi.fn()} retrying />, { locale: "en" });
    const retry = screen.getByRole("button", { name: "Try again" });
    expect(retry.getAttribute("aria-busy")).toBe("true");
  });
});

describe("PermissionDenied", () => {
  it("explains the missing permission without exposing data", async () => {
    renderWithI18n(<PermissionDenied />, { locale: "ar" });
    expect(screen.getByRole("heading", { name: "الوصول غير مسموح" })).toBeTruthy();
    await expectNoSeriousA11yViolations();
  });
});

describe("OfflineBanner", () => {
  it("appears in a live region when the connection drops and disappears when it returns", async () => {
    renderWithI18n(<OfflineBanner />);
    const region = screen.getByRole("status");
    expect(region.textContent).toBe("");

    act(() => {
      setOnline(false);
    });
    expect(region.textContent).toContain("Vous êtes hors ligne.");
    expect(region.querySelector("svg")).not.toBeNull();
    await expectNoSeriousA11yViolations();

    act(() => {
      setOnline(true);
    });
    expect(region.textContent).toBe("");
  });
});
