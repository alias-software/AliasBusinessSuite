// T07b/T08 additions to the design system: sign-out in the user menu, leading media in the drawer header,
// focus return to the element that opened a route-driven drawer.
import { screen, waitFor, within } from "@testing-library/react";
import { useRef, useState } from "react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { expectNoSeriousA11yViolations } from "../test/axe";
import { renderWithI18n } from "../test/render";
import { AppShell } from "./AppShell";
import { Badge } from "./Badge";
import { Button } from "./Button";
import { DensityProvider } from "./DensityProvider";
import { Drawer, DrawerContent } from "./Drawer";
import { Monogram } from "./Monogram";
import { CompanySwitcher } from "./CompanySwitcher";
import { LanguageSwitcher } from "./LanguageSwitcher";
import { UserMenu } from "./UserMenu";

describe("UserMenu — sign out", () => {
  it("offers 'Se déconnecter' after the display preferences, keyboard only", async () => {
    const user = userEvent.setup();
    const onSignOut = vi.fn();
    renderWithI18n(
      <DensityProvider userId="u-1">
        <UserMenu user={{ name: "Yasmine Benali", detail: "Commerciale" }} onSignOut={onSignOut} />
      </DensityProvider>,
    );
    screen.getByRole("button", { name: /^YB – Yasmine Benali[,،] / }).focus();
    await user.keyboard("{Enter}");
    const menu = screen.getByRole("menu");
    const items = [...menu.querySelectorAll('[role^="menuitem"]')];
    expect(items.map((item) => item.getAttribute("role"))).toEqual([
      "menuitemradio",
      "menuitemradio",
      "menuitem",
    ]);
    expect(items.at(-1)?.textContent).toBe("Se déconnecter");
    await expectNoSeriousA11yViolations(menu);
    // Focus starts on Comfortable; Compact, then sign out.
    await user.keyboard("{ArrowDown}{ArrowDown}{Enter}");
    expect(onSignOut).toHaveBeenCalledTimes(1);
  });

  it("has no sign-out item without a handler, and translates it in Arabic", async () => {
    const user = userEvent.setup();
    const { unmount } = renderWithI18n(
      <DensityProvider>
        <UserMenu user={{ name: "Yasmine Benali" }} />
      </DensityProvider>,
    );
    await user.click(screen.getByRole("button", { name: /^YB – Yasmine Benali[,،] / }));
    expect(screen.queryByRole("menuitem")).toBeNull();
    unmount();

    renderWithI18n(
      <DensityProvider>
        <UserMenu user={{ name: "Yasmine Benali" }} onSignOut={() => undefined} />
      </DensityProvider>,
      { locale: "ar" },
    );
    await user.click(screen.getByRole("button", { name: /^YB – Yasmine Benali[,،] / }));
    expect(screen.getByRole("menuitem", { name: "تسجيل الخروج" })).toBeTruthy();
  });
});

describe("DrawerContent — media", () => {
  it("renders the media before the title, hidden from assistive technology when decorative", async () => {
    renderWithI18n(
      <Drawer open>
        <DrawerContent
          title="Sahara Emballages SA"
          media={<Monogram name="Sahara Emballages SA" />}
        >
          <p>Fiche</p>
        </DrawerContent>
      </Drawer>,
    );
    const dialog = screen.getByRole("dialog", { name: "Sahara Emballages SA" });
    const heading = within(dialog).getByRole("heading", { name: "Sahara Emballages SA" });
    const media = dialog.querySelector("[data-drawer-media]");
    expect(media?.textContent).toBe("SE");
    expect(
      media !== null &&
        Boolean(media.compareDocumentPosition(heading) & Node.DOCUMENT_POSITION_FOLLOWING),
    ).toBe(true);
    await expectNoSeriousA11yViolations(dialog);
  });
});

function RouteDrawer() {
  // Mimics the CRM: a link-like button opens the sheet by state (no DrawerTrigger), closing unmounts it.
  const [open, setOpen] = useState(false);
  return (
    <>
      <button
        type="button"
        onClick={() => {
          setOpen(true);
        }}
      >
        Sahara Emballages SA
      </button>
      {open ? (
        <Drawer
          open
          onOpenChange={(next) => {
            if (!next) setOpen(false);
          }}
        >
          <DrawerContent title="Sahara Emballages SA">
            <p>Fiche</p>
          </DrawerContent>
        </Drawer>
      ) : null}
    </>
  );
}

describe("DrawerContent — focus return", () => {
  it("returns focus to the element that opened it, without a DrawerTrigger", async () => {
    const user = userEvent.setup();
    renderWithI18n(<RouteDrawer />);
    const opener = screen.getByRole("button", { name: "Sahara Emballages SA" });
    opener.focus();
    await user.keyboard("{Enter}");
    expect(screen.getByRole("dialog", { name: "Sahara Emballages SA" })).toBeTruthy();
    await user.keyboard("{Escape}");
    await waitFor(() => {
      expect(document.activeElement).toBe(opener);
    });
  });
});

function MountedClosedDrawer({ mounted }: { readonly mounted: boolean }) {
  // Like the AppShell mobile menu: the sheet stays mounted while closed.
  const [open, setOpen] = useState(false);
  return (
    <>
      <button type="button">Autre</button>
      <button
        type="button"
        onClick={() => {
          setOpen(true);
        }}
      >
        Ouvrir
      </button>
      {mounted ? (
        <Drawer open={open} onOpenChange={setOpen}>
          <DrawerContent title="Menu">
            <p>Contenu</p>
          </DrawerContent>
        </Drawer>
      ) : null}
    </>
  );
}

describe("DrawerContent — focus return records the opener at open time (review L1)", () => {
  it("returns focus to the element focused when it opened, not when it mounted", async () => {
    const user = userEvent.setup();
    const { rerender } = renderWithI18n(<MountedClosedDrawer mounted={false} />);
    screen.getByRole("button", { name: "Autre" }).focus();
    rerender(<MountedClosedDrawer mounted />);
    const opener = screen.getByRole("button", { name: "Ouvrir" });
    opener.focus();
    await user.keyboard("{Enter}");
    expect(screen.getByRole("dialog", { name: "Menu" })).toBeTruthy();
    await user.keyboard("{Escape}");
    await waitFor(() => {
      expect(document.activeElement).toBe(opener);
    });
  });
});

describe("header menus are not modal (QA F3: aria-hidden-focus)", () => {
  it.each(["company", "language", "user"] as const)(
    "the %s menu leaves the page reachable and passes axe while open",
    async (which) => {
      const user = userEvent.setup();
      renderWithI18n(
        <DensityProvider userId="u-1">
          <main>
            <a href="#x">Lien de la page</a>
            <CompanySwitcher
              companies={[
                { id: "a", name: "Atlas Démo SARL" },
                { id: "b", name: "Oasis Démo SA" },
              ]}
              currentId="a"
              onSelect={() => undefined}
            />
            <LanguageSwitcher />
            <UserMenu user={{ name: "Yasmine Benali" }} onSignOut={() => undefined} />
          </main>
        </DensityProvider>,
      );
      const trigger = {
        company: () => screen.getByRole("button", { name: /, changer de société$/ }),
        language: () => screen.getByRole("button", { name: /, changer de langue$/ }),
        user: () => screen.getByRole("button", { name: /^YB – Yasmine Benali[,،] / }),
      }[which]();
      trigger.focus();
      await user.keyboard("{Enter}");
      expect(screen.getByRole("menu")).toBeTruthy();
      expect(document.querySelector("[aria-hidden='true'] a[href='#x']")).toBeNull();
      await expectNoSeriousA11yViolations();
      await user.keyboard("{Escape}");
      expect(document.activeElement).toBe(trigger);
    },
  );
});

describe("CompanySwitcher — active company visible on a phone (QA F4, revised in round 4 H1)", () => {
  it("shows the company monogram on a phone and the truncated name from 640 px, full name in its title", () => {
    renderWithI18n(
      <CompanySwitcher
        companies={[
          { id: "a", name: "Atlas Démo SARL" },
          { id: "b", name: "Oasis Démo SA" },
        ]}
        currentId="a"
        onSelect={() => undefined}
      />,
    );
    const trigger = screen.getByRole("button", { name: /, changer de société$/ });
    // Round 4 H1: the name no longer squeezes the language switcher and user menu out of a phone header;
    // the visible short form below 640 px is the company monogram.
    expect(within(trigger).getByText("AD").className).toMatch(/\bsm:hidden\b/);
    const name = within(trigger).getByText("Atlas Démo SARL");
    expect(name.className).toMatch(/(^|\s)hidden\s.*\bsm:inline\b/);
    expect(name.className).toMatch(/\btruncate\b/);
    expect(name.getAttribute("title")).toBe("Atlas Démo SARL");
    expect(trigger.hasAttribute("title")).toBe(false);
  });
});

function RouteFormDrawer() {
  // Like the CRM create sheet: route-opened (no DrawerTrigger), opens on a form field, closing unmounts it.
  const [open, setOpen] = useState(false);
  const field = useRef<HTMLInputElement>(null);
  return (
    <>
      <button
        type="button"
        onClick={() => {
          setOpen(true);
        }}
      >
        Nouveau compte
      </button>
      {open ? (
        <Drawer
          open
          onOpenChange={(next) => {
            if (!next) setOpen(false);
          }}
        >
          <DrawerContent title="Nouveau compte client" initialFocusRef={field}>
            <button type="button">Avant</button>
            <label>
              Raison sociale
              <input ref={field} />
            </label>
          </DrawerContent>
        </Drawer>
      ) : null}
    </>
  );
}

describe("DrawerContent — initial focus (review F-R2-1)", () => {
  it("opens on the initial-focus element and still returns focus to the opener on close", async () => {
    const user = userEvent.setup();
    renderWithI18n(<RouteFormDrawer />);
    const opener = screen.getByRole("button", { name: "Nouveau compte" });
    opener.focus();
    await user.keyboard("{Enter}");
    const dialog = screen.getByRole("dialog", { name: "Nouveau compte client" });
    await waitFor(() => {
      expect(document.activeElement).toBe(within(dialog).getByLabelText("Raison sociale"));
    });
    await user.keyboard("{Escape}");
    await waitFor(() => {
      expect(document.activeElement).toBe(opener);
    });
  });
});

describe("direction of user data in the header (T09b)", () => {
  const arabicName = "\u0634\u0631\u0643\u0629 \u0627\u0644\u0623\u0637\u0644\u0633 (SARL)";

  it("isolates company and user names, in the menu and on the triggers", async () => {
    const user = userEvent.setup();
    renderWithI18n(
      <DensityProvider>
        <CompanySwitcher
          companies={[
            { id: "a", name: arabicName, detail: "Commercial" },
            { id: "b", name: "Oasis Démo SA" },
          ]}
          currentId="a"
          onSelect={() => undefined}
        />
        <UserMenu user={{ name: arabicName, detail: "Commercial" }} />
      </DensityProvider>,
    );
    const [company, person] = screen.getAllByRole("button");
    if (!company || !person) throw new Error("two header controls expected");
    for (const trigger of [company, person]) {
      expect(within(trigger).getByText(arabicName).tagName).toBe("BDI");
    }
    company.focus();
    await user.keyboard("{Enter}");
    const item = screen.getByRole("menuitemradio", { name: new RegExp("SARL") });
    expect(within(item).getByText(arabicName).tagName).toBe("BDI");
    expect(within(item).getByText("Commercial").tagName).toBe("BDI");
  });
});

// jsdom has no layout: these pin the classes; the browser run of T09b measured them (T09b handover).
describe("large text, 200 % at 320 px (T09b, WCAG 1.4.4)", () => {
  const classesOf = (element: Element | null | undefined) =>
    (element?.getAttribute("class") ?? "").split(/\s+/);

  it("lets the header controls take a second row, and the header grow", () => {
    renderWithI18n(
      <AppShell headerEnd={<LanguageSwitcher />}>
        <p>Contenu</p>
      </AppShell>,
    );
    const row = screen.getByRole("banner").firstElementChild;
    expect(classesOf(row)).toEqual(
      expect.arrayContaining(["flex-wrap", "min-h-(--alias-shell-header-height)"]),
    );
  });

  it("lets a button wrap its text instead of leaving its container", () => {
    renderWithI18n(<Button>Nouveau compte</Button>);
    const classes = classesOf(screen.getByRole("button"));
    expect(classes).toEqual(
      expect.arrayContaining(["max-w-full", "min-h-(--alias-control-height-md)"]),
    );
    expect(classes).not.toContain("whitespace-nowrap");
  });

  it("wraps the text of a badge at every width, except in a table (review CR-3)", () => {
    renderWithI18n(<Badge>Saisi dans ALIAS</Badge>);
    const text = screen.getByText("Saisi dans ALIAS");
    const badge = classesOf(text.parentElement);
    expect(badge).toEqual(expect.arrayContaining(["min-h-6.5", "in-[td]:whitespace-nowrap"]));
    expect([...badge, ...classesOf(text)]).not.toContain("whitespace-nowrap");
    expect([...badge, ...classesOf(text)]).not.toContain("truncate");
  });

  it("scrolls the whole sheet when it is too short for its header, content and footer", () => {
    renderWithI18n(
      <Drawer open>
        <DrawerContent title="Fiche" footer={<Button>Créer</Button>}>
          <p>Contenu</p>
        </DrawerContent>
      </Drawer>,
    );
    const dialog = screen.getByRole("dialog");
    expect(classesOf(dialog)).toContain("overflow-y-auto");
    expect(classesOf(screen.getByText("Contenu").parentElement)).toContain(
      "min-h-(--alias-drawer-body-min-height)",
    );
  });
});
