import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Users } from "lucide-react";
import { describe, expect, it, vi } from "vitest";
import { expectNoSeriousA11yViolations } from "../test/axe";
import { renderWithI18n } from "../test/render";
import { AppShell, type NavigationItem } from "./AppShell";
import { LanguageSwitcher } from "./LanguageSwitcher";

const navigation: readonly NavigationItem[] = [
  { id: "accounts", label: "Comptes", href: "/accounts", icon: Users, current: true },
  { id: "contacts", label: "Contacts", href: "/contacts" },
];

describe("AppShell", () => {
  it("has landmarks, a skip link, the wordmark and the current page marked", async () => {
    renderWithI18n(
      <AppShell navigation={navigation} headerEnd={<LanguageSwitcher />}>
        <h1>Comptes</h1>
      </AppShell>,
    );
    expect(screen.getByRole("banner")).toBeTruthy();
    expect(screen.getByRole("main")).toBeTruthy();
    const nav = screen.getByRole("navigation", { name: "Navigation principale" });
    expect(nav.className).toMatch(/\bhidden\b.*\blg:block\b/);
    expect(within(nav).getByRole("link", { name: "Comptes" }).getAttribute("aria-current")).toBe(
      "page",
    );
    expect(screen.getByRole("link", { name: "ALIAS — accueil" }).textContent).toBe("ALIAS");
    expect(screen.queryByText(/ALIAS Informatique/)).toBeNull();
    await expectNoSeriousA11yViolations();
  });

  it("starts the tab order with the skip link to the main content", async () => {
    const user = userEvent.setup();
    renderWithI18n(
      <AppShell navigation={navigation}>
        <h1>Comptes</h1>
      </AppShell>,
    );
    await user.tab();
    const skip = screen.getByRole("link", { name: "Aller au contenu principal" });
    expect(document.activeElement).toBe(skip);
    expect(skip.getAttribute("href")).toBe("#alias-main");
    expect(screen.getByRole("main").id).toBe("alias-main");
  });

  it("opens the navigation drawer on small screens and closes it after navigating", async () => {
    const user = userEvent.setup();
    const onNavigate = vi.fn((_item: NavigationItem, event: { preventDefault: () => void }) => {
      event.preventDefault();
    });
    renderWithI18n(
      <AppShell navigation={navigation} onNavigate={onNavigate}>
        <h1>Comptes</h1>
      </AppShell>,
    );
    const menuButton = screen.getByRole("button", { name: "Ouvrir le menu de navigation" });
    expect(menuButton.className).toMatch(/\blg:hidden\b/);
    await user.click(menuButton);
    const drawer = screen.getByRole("dialog", { name: "Menu" });
    // The dialog and the navigation landmark inside it have distinct names (review F13).
    expect(within(drawer).getByRole("navigation", { name: "Navigation principale" })).toBeTruthy();
    // Start side: the left in French, the right in Arabic.
    expect(drawer.className).toMatch(/\bstart-0\b/);
    await user.click(within(drawer).getByRole("link", { name: "Contacts" }));
    expect(onNavigate).toHaveBeenCalledOnce();
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("renders in Arabic right-to-left with translated chrome", async () => {
    renderWithI18n(
      <AppShell navigation={navigation}>
        <h1>الحسابات</h1>
      </AppShell>,
      { locale: "ar" },
    );
    expect(document.documentElement.dir).toBe("rtl");
    expect(document.documentElement.lang).toBe("ar");
    expect(screen.getByRole("navigation", { name: "التنقل الرئيسي" }).className).toMatch(
      /\bborder-e\b/,
    );
    expect(screen.getByRole("button", { name: "فتح قائمة التنقل" })).toBeTruthy();
    await expectNoSeriousA11yViolations();
  });

  it("has no navigation column or menu button without navigation items", () => {
    renderWithI18n(
      <AppShell>
        <h1>ALIAS CRM</h1>
      </AppShell>,
    );
    expect(screen.queryByRole("navigation")).toBeNull();
    expect(screen.queryByRole("button", { name: "Ouvrir le menu de navigation" })).toBeNull();
  });
});
