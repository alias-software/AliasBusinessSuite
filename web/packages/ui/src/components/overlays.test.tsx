import { useLocale } from "@alias/i18n";
import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { expectNoSeriousA11yViolations } from "../test/axe";
import { renderWithI18n } from "../test/render";
import { Button } from "./Button";
import { CompanySwitcher } from "./CompanySwitcher";
import { Dialog, DialogClose, DialogContent, DialogTrigger } from "./Dialog";
import { Drawer, DrawerContent, DrawerTrigger } from "./Drawer";
import { LanguageSwitcher } from "./LanguageSwitcher";
import { mainContentId } from "./main-content";
import { ToastProvider } from "./Toast";
import { useToast } from "./toast-context";

describe("Dialog", () => {
  function Example() {
    return (
      <Dialog>
        <DialogTrigger asChild>
          <Button>Supprimer</Button>
        </DialogTrigger>
        <DialogContent
          title="Supprimer le compte ?"
          description="Cette action est définitive."
          footer={
            <DialogClose asChild>
              <Button variant="secondary">Annuler</Button>
            </DialogClose>
          }
        >
          <p>Le compte sera supprimé.</p>
        </DialogContent>
      </Dialog>
    );
  }

  it("opens from the keyboard, traps focus, closes on Escape and restores focus", async () => {
    const user = userEvent.setup();
    renderWithI18n(<Example />);
    const trigger = screen.getByRole("button", { name: "Supprimer" });
    await user.tab();
    await user.keyboard("{Enter}");

    const dialog = screen.getByRole("dialog", { name: "Supprimer le compte ?" });
    expect(dialog.getAttribute("aria-describedby")).toBeTruthy();
    expect(dialog.contains(document.activeElement)).toBe(true);
    // Translated close button.
    expect(within(dialog).getByRole("button", { name: "Fermer la fenêtre" })).toBeTruthy();
    await expectNoSeriousA11yViolations(dialog);

    await user.tab();
    await user.tab();
    await user.tab();
    expect(dialog.contains(document.activeElement)).toBe(true);

    await user.keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(document.activeElement).toBe(trigger);
  });

  it("translates the close button in Arabic", async () => {
    const user = userEvent.setup();
    renderWithI18n(<Example />, { locale: "ar" });
    await user.click(screen.getByRole("button", { name: "Supprimer" }));
    expect(screen.getByRole("button", { name: "إغلاق النافذة" })).toBeTruthy();
  });
});

describe("Drawer", () => {
  function Example({ side }: { readonly side?: "start" | "end" }) {
    return (
      <Drawer>
        <DrawerTrigger asChild>
          <Button>Nouveau client</Button>
        </DrawerTrigger>
        <DrawerContent title="Nouveau client" {...(side ? { side } : {})}>
          <input aria-label="Nom" />
        </DrawerContent>
      </Drawer>
    );
  }

  it("is a modal side sheet anchored to the logical end side", async () => {
    const user = userEvent.setup();
    renderWithI18n(<Example />);
    await user.click(screen.getByRole("button", { name: "Nouveau client" }));
    const drawer = screen.getByRole("dialog", { name: "Nouveau client" });
    expect(drawer.getAttribute("data-side")).toBe("end");
    expect(drawer.className).toMatch(/\bend-0\b/);
    expect(drawer.className).not.toMatch(/\b(left|right)-0\b/);
    expect(screen.getByRole("button", { name: "Fermer le panneau" })).toBeTruthy();
    await expectNoSeriousA11yViolations(drawer);
    await user.keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("uses the same logical classes in RTL (opens from the left in Arabic)", async () => {
    const user = userEvent.setup();
    renderWithI18n(<Example side="start" />, { locale: "ar" });
    expect(document.documentElement.dir).toBe("rtl");
    await user.click(screen.getByRole("button", { name: "Nouveau client" }));
    const drawer = screen.getByRole("dialog");
    expect(drawer.className).toMatch(/\bstart-0\b/);
    expect(screen.getByRole("button", { name: "إغلاق اللوحة" })).toBeTruthy();
  });
});

describe("Drawer focus on close, when the opener cannot take it back (T09d R3-1)", () => {
  function Page({ disabled = false }: { readonly disabled?: boolean }) {
    return (
      <>
        <Drawer>
          <DrawerTrigger asChild>
            <Button disabled={disabled}>Menu</Button>
          </DrawerTrigger>
          <DrawerContent title="Menu">
            <input aria-label="Nom" />
          </DrawerContent>
        </Drawer>
        <main id={mainContentId} tabIndex={-1} />
      </>
    );
  }

  async function openMenu() {
    const user = userEvent.setup();
    const { rerender } = renderWithI18n(<Page />);
    const opener = screen.getByRole("button", { name: "Menu" });
    await user.click(opener);
    await screen.findByRole("dialog", { name: "Menu" });
    return { user, opener, rerender };
  }

  it("returns to the opener when it can take the focus", async () => {
    const { user, opener } = await openMenu();
    await user.keyboard("{Escape}");
    await waitFor(() => {
      expect(document.activeElement).toBe(opener);
    });
  });

  it("goes to the page's content when the opener is disabled", async () => {
    const { user, rerender } = await openMenu();
    rerender(<Page disabled />);
    await user.keyboard("{Escape}");
    await waitFor(() => {
      expect(document.activeElement).toBe(screen.getByRole("main"));
    });
  });

  it("goes to the page's content when the opener is hidden", async () => {
    const { user, opener } = await openMenu();
    // jsdom has no layout: a browser ignores focus() on an element without a box, so the double does the same.
    const focus = vi.spyOn(opener, "focus").mockImplementation(() => undefined);
    await user.keyboard("{Escape}");
    await waitFor(() => {
      expect(document.activeElement).toBe(screen.getByRole("main"));
    });
    expect(focus).toHaveBeenCalled();
  });
});

describe("Toast", () => {
  function Trigger() {
    const toast = useToast();
    return (
      <Button
        onClick={() => {
          toast.show({ title: "Compte enregistré", tone: "success" });
        }}
      >
        Enregistrer
      </Button>
    );
  }

  it("shows a notification with a non-colour tone cue and a translated close button", async () => {
    const user = userEvent.setup();
    renderWithI18n(
      <ToastProvider>
        <Trigger />
      </ToastProvider>,
    );
    expect(screen.getByRole("region", { name: /Notifications \(F8\)/ })).toBeTruthy();
    await user.click(screen.getByRole("button", { name: "Enregistrer" }));
    const toast = screen.getByText("Compte enregistré").closest("li");
    expect(toast).not.toBeNull();
    expect(toast?.textContent).toContain("Succès");
    expect(toast?.querySelector("svg")).not.toBeNull();
    await expectNoSeriousA11yViolations();

    await user.click(screen.getByRole("button", { name: "Fermer la notification" }));
    expect(screen.queryByText("Compte enregistré")).toBeNull();
  });

  it("fails loudly outside the provider", () => {
    const spy = vi.spyOn(console, "error").mockImplementation(() => undefined);
    expect(() => renderWithI18n(<Trigger />)).toThrow(/ToastProvider/);
    spy.mockRestore();
  });
});

describe("LanguageSwitcher", () => {
  function Probe() {
    const { locale, direction } = useLocale();
    return <output>{`${locale}/${direction}`}</output>;
  }

  it("switches to Arabic with the keyboard and sets <html lang dir>", async () => {
    const user = userEvent.setup();
    renderWithI18n(
      <>
        <LanguageSwitcher />
        <Probe />
      </>,
    );
    const trigger = screen.getByRole("button", {
      name: "Français, changer de langue",
    });
    expect(trigger.textContent).toContain("Français");
    await user.tab();
    expect(document.activeElement).toBe(trigger);
    await user.keyboard("{Enter}");

    const menu = screen.getByRole("menu");
    const items = within(menu).getAllByRole("menuitemradio");
    expect(items.map((item) => item.getAttribute("lang"))).toEqual(["fr", "en", "ar"]);
    expect(items[0]?.getAttribute("aria-checked")).toBe("true");
    await expectNoSeriousA11yViolations(menu);

    await user.keyboard("{ArrowDown}{ArrowDown}{Enter}");
    await act(async () => {
      await Promise.resolve();
    });
    expect(screen.getByText("ar/rtl")).toBeTruthy();
    expect(document.documentElement.lang).toBe("ar");
    expect(document.documentElement.dir).toBe("rtl");
    expect(screen.getByRole("button", { name: /تغيير اللغة/ })).toBeTruthy();
  });
});

describe("CompanySwitcher", () => {
  const companies = [
    { id: "c1", name: "Société Atlas", detail: "ATL" },
    { id: "c2", name: "Société Rif", detail: "RIF" },
  ];

  it("selects another company from the keyboard", async () => {
    const user = userEvent.setup();
    const onSelect = vi.fn();
    renderWithI18n(<CompanySwitcher companies={companies} currentId="c1" onSelect={onSelect} />);
    const trigger = screen.getByRole("button", {
      name: "SA – Société Atlas, changer de société",
    });
    await user.tab();
    expect(document.activeElement).toBe(trigger);
    await user.keyboard("{Enter}");
    const items = within(screen.getByRole("menu")).getAllByRole("menuitemradio");
    expect(items).toHaveLength(2);
    expect(items[0]?.getAttribute("aria-checked")).toBe("true");
    await expectNoSeriousA11yViolations(screen.getByRole("menu"));
    await user.keyboard("{ArrowDown}{Enter}");
    expect(onSelect).toHaveBeenCalledWith("c2");
  });

  it("shows the single company without a menu, and the empty and loading states", () => {
    const { rerender } = renderWithI18n(
      <CompanySwitcher
        companies={[companies[0] ?? { id: "", name: "" }]}
        currentId="c1"
        onSelect={vi.fn()}
      />,
    );
    expect(screen.queryByRole("button")).toBeNull();
    expect(screen.getByText("Société : Société Atlas")).toBeTruthy();

    rerender(<CompanySwitcher companies={[]} currentId={undefined} onSelect={vi.fn()} />);
    expect(screen.getByText("Aucune société disponible")).toBeTruthy();

    const status = screen.getByRole("status");
    expect(status.textContent).toBe("");
    rerender(<CompanySwitcher companies={[]} currentId={undefined} onSelect={vi.fn()} loading />);
    // Same persistent live region, its text changes (review F3).
    expect(screen.getByRole("status")).toBe(status);
    expect(status.textContent).toBe("Chargement des sociétés…");
  });
});
