// QA/code review round 4 of T08: the header controls stay inside the band at every width (H1, regression of
// QA F4), and a single company is not squeezed to one letter on a phone (L1). jsdom has no layout, so these
// tests pin the responsive contract (classes and tokens); the browser run at 320/390/768/1440 px in fr and ar
// checks the geometry (handover §6).
import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { expectNoSeriousA11yViolations } from "../test/axe";
import { renderWithI18n } from "../test/render";
import { AppShell } from "./AppShell";
import { CompanySwitcher } from "./CompanySwitcher";
import { DensityProvider } from "./DensityProvider";
import { LanguageSwitcher } from "./LanguageSwitcher";
import { Pagination } from "./Pagination";
import { UserMenu } from "./UserMenu";

const companies = [
  { id: "a", name: "Atlas Démo SARL" },
  { id: "b", name: "Oasis Démo SA" },
];

const classes = (element: Element) => (element.getAttribute("class") ?? "").split(/\s+/);

/** True when the element or an ancestor up to `stop` is unconditionally hidden or clips its content. */
function hiddenOrClipped(element: Element, stop: Element): string | undefined {
  for (let node: Element | null = element; node && node !== stop; node = node.parentElement) {
    const list = classes(node);
    if (list.includes("hidden")) return `hidden on <${node.tagName.toLowerCase()}>`;
    if (list.includes("overflow-hidden") && node !== element) {
      return `overflow-hidden on <${node.tagName.toLowerCase()}>`;
    }
  }
  return undefined;
}

const headerTarget = "h-(--alias-shell-header-control-size)";

function renderShell(locale: "fr" | "ar" = "fr") {
  return renderWithI18n(
    <DensityProvider userId="u-1">
      <AppShell
        productName="CRM"
        navigation={[
          { id: "accounts", label: "Comptes clients", href: "/accounts", current: true },
        ]}
        headerEnd={
          <>
            <CompanySwitcher companies={companies} currentId="a" onSelect={() => undefined} />
            <LanguageSwitcher />
            <UserMenu user={{ name: "Nadia Berrada" }} onSignOut={() => undefined} />
          </>
        }
      >
        <h1>Comptes clients</h1>
      </AppShell>
    </DensityProvider>,
    { locale },
  );
}

describe("H1 — header controls stay reachable on a phone", () => {
  it.each(["fr", "ar"] as const)(
    "[%s] no header control is hidden or clipped, and each is a 44 px target",
    async (locale) => {
      renderShell(locale);
      const header = screen.getByRole("banner");
      const triggers = [
        screen.getByRole("button", { name: /société|الشركة/ }),
        screen.getByRole("button", { name: /langue|اللغة/ }),
        screen.getByRole("button", { name: /^NB – Nadia Berrada[,،] / }),
      ];
      for (const trigger of triggers) {
        expect(hiddenOrClipped(trigger, header)).toBeUndefined();
        expect(classes(trigger)).toContain(headerTarget);
      }
      // The menu button (below 1024 px) has the same target.
      const menuButton = screen.getByRole("button", { name: /navigation|التنقل/ });
      expect(classes(menuButton)).toContain(headerTarget);
      expect(classes(menuButton)).toContain("w-(--alias-shell-header-control-size)");
      await expectNoSeriousA11yViolations();
    },
  );

  it("never clips the header row; the end-side controls do not shrink, the brand does", () => {
    renderShell();
    const header = screen.getByRole("banner");
    for (const element of header.querySelectorAll("*")) {
      // The lattice is an <svg> sized inside the row; nothing in the band may clip a control.
      expect(classes(element)).not.toContain("overflow-hidden");
    }
    const end = screen.getByRole("button", { name: /^NB – Nadia Berrada[,،] / }).parentElement;
    expect(classes(end ?? header)).toContain("shrink-0");
    expect(classes(end ?? header)).not.toContain("min-w-0");
    const home = screen.getByRole("link", { name: /ALIAS CRM/ });
    expect(classes(home)).toContain("min-w-0");
  });

  it("shows the brand mark and the product name on a phone, the full wordmark from 640 px", () => {
    renderShell();
    const home = screen.getByRole("link", { name: /ALIAS CRM/ });
    const wordmark = within(home).getByText("ALIAS");
    expect(classes(wordmark)).toEqual(expect.arrayContaining(["hidden", "sm:inline"]));
    const product = within(home).getByText("CRM");
    expect(hiddenOrClipped(product, home)).toBeUndefined();
  });

  it("keeps the full wordmark at every width without a product name", () => {
    renderWithI18n(
      <AppShell>
        <p>Contenu</p>
      </AppShell>,
    );
    const wordmark = within(screen.getByRole("link", { name: /ALIAS/ })).getByText("ALIAS");
    expect(classes(wordmark)).not.toContain("hidden");
  });

  it("the language switcher is a 44 px square below 768 px and shows the language name from 768 px", () => {
    renderWithI18n(<LanguageSwitcher />);
    const trigger = screen.getByRole("button", { name: /, changer de langue$/ });
    expect(classes(trigger)).toEqual(
      expect.arrayContaining([headerTarget, "min-w-(--alias-shell-header-control-size)"]),
    );
    const name = within(trigger).getByText("Français");
    expect(classes(name)).toEqual(expect.arrayContaining(["hidden", "md:inline"]));
  });

  it("the user menu trigger is at least a 44 px target, with and without a user", () => {
    renderWithI18n(
      <DensityProvider>
        <UserMenu />
        <UserMenu user={{ name: "Nadia Berrada" }} />
      </DensityProvider>,
    );
    for (const trigger of [
      screen.getByRole("button", { name: "Préférences d'affichage" }),
      screen.getByRole("button", { name: /^NB – Nadia Berrada[,،] / }),
    ]) {
      expect(classes(trigger)).toEqual(
        expect.arrayContaining([headerTarget, "min-w-(--alias-shell-header-control-size)"]),
      );
      expect(classes(trigger)).not.toContain("min-h-11");
    }
  });
});

describe("H1 — the company switcher collapses to the company monogram below 640 px", () => {
  it("shows the initials on a phone and the name from 640 px; the full name stays in the name", () => {
    renderWithI18n(
      <CompanySwitcher companies={companies} currentId="a" onSelect={() => undefined} />,
    );
    const trigger = screen.getByRole("button", {
      name: "AD – Atlas Démo SARL, changer de société",
    });
    // Round 5 L-2: no button-level title (it became the description); the name span has the tooltip.
    expect(trigger.hasAttribute("title")).toBe(false);
    // Named by its content, not aria-label: the visible initials are decorative (browser axe
    // label-content-name-mismatch), the visible name from 640 px is part of the hidden label.
    expect(trigger.hasAttribute("aria-label")).toBe(false);
    expect(classes(trigger)).toEqual(
      expect.arrayContaining([headerTarget, "w-(--alias-shell-header-control-size)", "sm:w-auto"]),
    );
    const monogram = within(trigger).getByText("AD");
    expect(monogram.getAttribute("aria-hidden")).toBe("true");
    expect(classes(monogram)).toContain("sm:hidden");
    const name = within(trigger).getByText("Atlas Démo SARL");
    expect(name.getAttribute("aria-hidden")).toBe("true");
    expect(classes(name)).toEqual(
      expect.arrayContaining([
        "hidden",
        "sm:inline",
        "truncate",
        "max-w-(--alias-company-switcher-name-max-width)",
      ]),
    );
  });

  it("lists every company with the active one checked (the full names on a phone)", async () => {
    const user = userEvent.setup();
    renderWithI18n(
      <CompanySwitcher companies={companies} currentId="a" onSelect={() => undefined} />,
    );
    screen.getByRole("button", { name: /, changer de société$/ }).focus();
    await user.keyboard("{Enter}");
    const items = screen.getAllByRole("menuitemradio");
    expect(items.map((item) => [item.textContent, item.getAttribute("aria-checked")])).toEqual([
      ["Atlas Démo SARL", "true"],
      ["Oasis Démo SA", "false"],
    ]);
  });
});

describe("L1 — a single company is not squeezed to one letter on a phone", () => {
  it.each(["fr", "ar"] as const)(
    "[%s] shows the monogram below 640 px and the capped name from 640 px",
    (locale) => {
      renderWithI18n(
        <CompanySwitcher
          companies={companies.slice(0, 1)}
          currentId="a"
          onSelect={() => undefined}
        />,
        { locale },
      );
      expect(screen.queryByRole("button")).toBeNull();
      const monogram = screen.getByText("AD");
      expect(classes(monogram)).toContain("sm:hidden");
      const wrapper = monogram.parentElement;
      expect(wrapper?.getAttribute("title")).toBe("\u2068Atlas Démo SARL\u2069"); // isolated (T09b)
      const name = screen.getByText("Atlas Démo SARL", { selector: "[aria-hidden='true']" });
      expect(classes(name)).toEqual(
        expect.arrayContaining([
          "hidden",
          "sm:inline",
          "truncate",
          "max-w-(--alias-company-switcher-name-max-width)",
        ]),
      );
      expect(screen.getByText(/Atlas Démo SARL/, { selector: ".sr-only" })).toBeTruthy();
    },
  );
});

describe("320 px — no page-level horizontal scroll from the pagination (browser finding, round 4)", () => {
  it("lets the previous/next buttons wrap", () => {
    renderWithI18n(<Pagination page={2} pageCount={3} onPageChange={() => undefined} />);
    const next = screen.getByRole("button", { name: /Page suivante/ });
    expect(classes(next.parentElement ?? next)).toContain("flex-wrap");
  });
});

describe("H1 — the no-company and loading states fit a phone header too (browser finding, round 4)", () => {
  it("shows only the icon below 640 px for 'no company', with the text kept for assistive technology", () => {
    renderWithI18n(
      <CompanySwitcher companies={[]} currentId={undefined} onSelect={() => undefined} />,
    );
    const text = screen.getByText("Aucune société disponible");
    expect(classes(text)).toEqual(
      expect.arrayContaining([
        "sr-only",
        "sm:not-sr-only",
        "sm:truncate",
        "sm:max-w-(--alias-company-switcher-name-max-width)",
      ]),
    );
    expect(text.parentElement?.getAttribute("title")).toBe("Aucune société disponible");
  });

  it("shows the loading bar only from 640 px", () => {
    const { container } = renderWithI18n(
      <CompanySwitcher companies={[]} currentId={undefined} onSelect={() => undefined} loading />,
    );
    const bar = container.querySelector(".animate-pulse");
    expect(classes(bar ?? container)).toEqual(expect.arrayContaining(["hidden", "sm:block"]));
  });
});
