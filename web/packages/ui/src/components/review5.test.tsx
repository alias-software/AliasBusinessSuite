// QA/code review round 5 of T08: header menus reflow at 320 × 200 CSS px (D1), long company names wrap in
// the menu (D2), the visible label starts the accessible name of each header control at every width (D3,
// D5), no duplicate description (L-2), robust initials (L-3), stable loading slot (Nit-2). jsdom has no
// layout or media queries: the responsive names are computed from the Tailwind classes below (the browser
// run at 320/390/640/1440 px in fr/en/ar checks the real result, handover §7).
import type { Locale } from "@alias/i18n";
import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { expectNoSeriousA11yViolations } from "../test/axe";
import { renderWithI18n } from "../test/render";
import { CompanySwitcher } from "./CompanySwitcher";
import { DensityProvider } from "./DensityProvider";
import { initialsOf } from "./initials";
import { LanguageSwitcher } from "./LanguageSwitcher";
import { menuContentClassName } from "./menu";
import { Monogram } from "./Monogram";
import { UserMenu } from "./UserMenu";

const companies = [
  { id: "a", name: "Atlas Démo SARL" },
  { id: "b", name: "Oasis Démo SA" },
];
const longLatin = "Société d'Études Électriques Ouarzazate SARL";
const longArabic = "شركة الأطلس للتجارة والتوزيع";

const classes = (element: Element) => (element.getAttribute("class") ?? "").split(/\s+/);

const breakpoints = [
  ["sm", 640],
  ["md", 768],
  ["lg", 1024],
] as const;
const displayed = ["inline", "block", "flex", "inline-flex", "inline-block"];

/** Whether the element is `display: none` at this viewport width, from its Tailwind classes. */
function hiddenAt(element: Element, width: number): boolean {
  const list = classes(element);
  let hidden = list.includes("hidden");
  for (const [prefix, min] of breakpoints) {
    if (width < min) {
      if (list.includes(`max-${prefix}:hidden`)) hidden = true;
      continue;
    }
    if (list.includes(`${prefix}:hidden`)) hidden = true;
    if (displayed.some((value) => list.includes(`${prefix}:${value}`))) hidden = false;
  }
  return hidden;
}

function srOnlyAt(element: Element, width: number): boolean {
  const list = classes(element);
  let srOnly = list.includes("sr-only");
  for (const [prefix, min] of breakpoints) {
    if (width >= min && list.includes(`${prefix}:not-sr-only`)) srOnly = false;
  }
  return srOnly;
}

const collapse = (text: string) => text.replace(/\s+/g, " ").trim();

/** Accessible name from content at this width (aria-hidden and display:none subtrees left out). */
function nameAt(trigger: HTMLElement, width: number): string {
  const label = trigger.getAttribute("aria-label");
  if (label !== null) return label;
  const walk = (node: Node): string => {
    if (node.nodeType === Node.TEXT_NODE) return node.textContent ?? "";
    if (!(node instanceof Element)) return "";
    if (node.getAttribute("aria-hidden") === "true" || hiddenAt(node, width)) return "";
    return Array.from(node.childNodes).map(walk).join("");
  };
  return collapse(walk(trigger));
}

/** Text a sighted user sees at this width; the monogram counts only when it is the only text shown. */
function visibleTextAt(trigger: HTMLElement, width: number): string {
  const walk = (node: Node, withMonogram: boolean): string => {
    if (node.nodeType === Node.TEXT_NODE) return ` ${node.textContent ?? ""} `;
    if (!(node instanceof Element)) return "";
    if (hiddenAt(node, width) || srOnlyAt(node, width)) return "";
    if (!withMonogram && node.getAttribute("data-slot") === "monogram") return "";
    return Array.from(node.childNodes)
      .map((child) => walk(child, withMonogram))
      .join("");
  };
  return collapse(walk(trigger, false)) || collapse(walk(trigger, true));
}

// Label in name (WCAG 2.5.3) as axe compares it: punctuation and case ignored.
const comparable = (text: string) =>
  collapse(text.replace(/[\p{P}\p{S}]/gu, " ")).toLocaleLowerCase("fr");

function expectLabelStartsName(trigger: HTMLElement, width: number) {
  const visible = visibleTextAt(trigger, width);
  const name = nameAt(trigger, width);
  if (visible !== "") expect(comparable(name).startsWith(comparable(visible))).toBe(true);
}

function renderHeaderControls(locale: Locale) {
  return renderWithI18n(
    <DensityProvider userId="u-1">
      <CompanySwitcher companies={companies} currentId="a" onSelect={() => undefined} />
      <LanguageSwitcher />
      <UserMenu
        user={{ name: "Nadia Berrada", detail: "Commercial" }}
        onSignOut={() => undefined}
      />
    </DensityProvider>,
    { locale },
  );
}

const expectedNames: Record<
  Locale,
  { company: [string, string]; language: string; user: [string, string] }
> = {
  fr: {
    company: ["AD – Atlas Démo SARL, changer de société", "Atlas Démo SARL, changer de société"],
    language: "Français, changer de langue",
    user: [
      "NB – Nadia Berrada, Commercial, menu utilisateur",
      "Nadia Berrada, Commercial, menu utilisateur",
    ],
  },
  en: {
    company: ["AD – Atlas Démo SARL, change company", "Atlas Démo SARL, change company"],
    language: "English, change language",
    user: ["NB – Nadia Berrada, Commercial, user menu", "Nadia Berrada, Commercial, user menu"],
  },
  ar: {
    company: ["AD – Atlas Démo SARL، تغيير الشركة", "Atlas Démo SARL، تغيير الشركة"],
    language: "العربية، تغيير اللغة",
    user: [
      "NB – Nadia Berrada، Commercial، قائمة المستخدم",
      "Nadia Berrada، Commercial، قائمة المستخدم",
    ],
  },
};

describe("D3/D5 — the visible label starts the accessible name of each header control", () => {
  it.each(["fr", "en", "ar"] as const)("[%s] names at 320, 640, 768 and 1024 px", (locale) => {
    renderHeaderControls(locale);
    const expected = expectedNames[locale];
    const [company, language, user] = screen.getAllByRole("button");
    if (!company || !language || !user) throw new Error("three header controls expected");

    expect(nameAt(company, 320)).toBe(expected.company[0]);
    expect(nameAt(company, 640)).toBe(expected.company[1]);
    expect(nameAt(company, 1440)).toBe(expected.company[1]);
    expect(nameAt(language, 320)).toBe(expected.language);
    expect(nameAt(language, 1440)).toBe(expected.language);
    expect(nameAt(user, 320)).toBe(expected.user[0]);
    expect(nameAt(user, 768)).toBe(expected.user[0]);
    expect(nameAt(user, 1024)).toBe(expected.user[1]);
    // jsdom applies no media query: its name is the phone one.
    expect(company.textContent).toContain("Atlas Démo SARL");
    expect(screen.getByRole("button", { name: expected.company[0] })).toBe(company);
    expect(screen.getByRole("button", { name: expected.user[0] })).toBe(user);

    for (const width of [320, 390, 640, 768, 1024, 1440]) {
      for (const trigger of [company, language, user]) expectLabelStartsName(trigger, width);
    }
    // What is visible, for the record: initials on a phone, the names from their breakpoint.
    expect(visibleTextAt(company, 320)).toBe("AD");
    expect(visibleTextAt(company, 640)).toBe("Atlas Démo SARL");
    expect(visibleTextAt(user, 390)).toBe("NB");
    expect(visibleTextAt(user, 1024)).toBe("Nadia Berrada Commercial");
  });

  it.each(["fr", "en", "ar"] as const)(
    "[%s] passes axe with label-content-name-mismatch",
    async (locale) => {
      const { container } = renderHeaderControls(locale);
      await expectNoSeriousA11yViolations(container);
    },
  );

  it("names a user without a role with the name and the menu purpose", () => {
    renderWithI18n(
      <DensityProvider>
        <UserMenu user={{ name: "Nadia Berrada" }} />
      </DensityProvider>,
    );
    const trigger = screen.getByRole("button", { name: "NB – Nadia Berrada, menu utilisateur" });
    expect(nameAt(trigger, 1024)).toBe("Nadia Berrada, menu utilisateur");
  });
});

describe("L-2 — the company switcher name is not repeated as its description", () => {
  it("has no title or description on the button; the name span keeps the tooltip from 640 px", () => {
    renderWithI18n(
      <CompanySwitcher companies={companies} currentId="a" onSelect={() => undefined} />,
    );
    const trigger = screen.getByRole("button", { name: /Atlas Démo SARL, changer de société/ });
    expect(trigger.hasAttribute("title")).toBe(false);
    expect(trigger.hasAttribute("aria-describedby")).toBe(false);
    expect(trigger.hasAttribute("aria-description")).toBe(false);
    const name = within(trigger).getByText("Atlas Démo SARL");
    expect(name.getAttribute("title")).toBe("Atlas Démo SARL");
    expect(name.getAttribute("aria-hidden")).toBe("true");
  });
});

describe("D1 — header menus fit the space below the header and scroll (WCAG 1.4.10)", () => {
  it("caps the shared menu class at Radix's available height and scrolls vertically", () => {
    expect(menuContentClassName).toContain(
      "max-h-(--radix-dropdown-menu-content-available-height)",
    );
    expect(menuContentClassName).toContain("overflow-y-auto");
    expect(menuContentClassName).toContain("max-w-(--alias-menu-max-width)");
  });

  it.each(["fr", "ar"] as const)(
    "[%s] the user, language and company menus use it, and the keyboard reaches sign-out",
    async (locale) => {
      const user = userEvent.setup();
      const onSignOut = () => undefined;
      renderWithI18n(
        <DensityProvider userId="u-1">
          <CompanySwitcher companies={companies} currentId="a" onSelect={() => undefined} />
          <LanguageSwitcher />
          <UserMenu user={{ name: "Nadia Berrada" }} onSignOut={onSignOut} />
        </DensityProvider>,
        { locale },
      );
      for (const trigger of screen.getAllByRole("button")) {
        trigger.focus();
        await user.keyboard("{Enter}");
        const menu = screen.getByRole("menu");
        expect(classes(menu)).toEqual(
          expect.arrayContaining([
            "max-h-(--radix-dropdown-menu-content-available-height)",
            "overflow-y-auto",
          ]),
        );
        await user.keyboard("{Escape}");
      }
      const userTrigger = screen.getAllByRole("button").at(-1);
      userTrigger?.focus();
      await user.keyboard("{Enter}{End}");
      const signOut = screen.getByRole("menuitem", {
        name: locale === "fr" ? "Se déconnecter" : "تسجيل الخروج",
      });
      expect(document.activeElement).toBe(signOut);
    },
  );
});

describe("D2 — long company names wrap in the company menu", () => {
  it.each(["fr", "en", "ar"] as const)(
    "[%s] shows the full names, wrapped, not truncated",
    async (locale) => {
      const user = userEvent.setup();
      renderWithI18n(
        <CompanySwitcher
          companies={[
            { id: "a", name: longLatin, detail: "ERP 001 — Ouarzazate" },
            { id: "b", name: longArabic },
          ]}
          currentId="a"
          onSelect={() => undefined}
        />,
        { locale },
      );
      screen.getAllByRole("button")[0]?.focus();
      await user.keyboard("{Enter}");
      const items = screen.getAllByRole("menuitemradio");
      const [first, second] = items;
      if (!first || !second) throw new Error("two companies expected");
      expect(items.map((item) => item.textContent)).toEqual([
        `${longLatin}ERP 001 — Ouarzazate`,
        longArabic,
      ]);
      for (const name of [
        within(first).getByText(longLatin),
        within(second).getByText(longArabic),
      ]) {
        expect(classes(name)).not.toContain("truncate");
        expect(classes(name)).toContain("wrap-break-word");
        expect(name.hasAttribute("title")).toBe(false);
      }
      const detail = within(first).getByText("ERP 001 — Ouarzazate");
      expect(classes(detail)).not.toContain("truncate");
      await expectNoSeriousA11yViolations(screen.getByRole("menu"));
    },
  );
});

describe("L-3 — initials", () => {
  it.each([
    ["Sahara Emballages SA", "SE"],
    ["Socie\u0301te\u0301 Atlas", "SA"],
    ["e\u0301cole Atlas", "ÉA"],
    ["Électricité", "É"],
    [longArabic, "شا"],
    ["", ""],
    ["   ", ""],
    ["*** — ###", ""],
    ["3M Maroc", "3M"],
  ])("%j → %j", (name, initials) => {
    expect(initialsOf(name)).toBe(initials);
  });

  it("shows an icon in the monogram shape when the name has no initials", () => {
    const { container } = renderWithI18n(
      <>
        <Monogram name="***" shape="arch" />
        <Monogram name="" shape="round" />
      </>,
    );
    const monograms = container.querySelectorAll("[data-slot='monogram']");
    expect(monograms).toHaveLength(2);
    for (const monogram of monograms) {
      expect(monogram.textContent).toBe("");
      expect(monogram.querySelector("svg")).not.toBeNull();
      expect(monogram.getAttribute("aria-hidden")).toBe("true");
    }
  });

  it("names a switcher whose company has no initials without an empty prefix", () => {
    renderWithI18n(
      <CompanySwitcher
        companies={[
          { id: "a", name: "***" },
          { id: "b", name: "Oasis Démo SA" },
        ]}
        currentId="a"
        onSelect={() => undefined}
      />,
    );
    const trigger = screen.getByRole("button", { name: "***, changer de société" });
    expect(nameAt(trigger, 320)).toBe("***, changer de société");
  });
});

describe("Nit-2 — the loading slot keeps the 44 px width below 640 px", () => {
  it("uses the header control size below sm and auto from sm", () => {
    const { container } = renderWithI18n(
      <CompanySwitcher companies={[]} currentId={undefined} onSelect={() => undefined} loading />,
    );
    const slot = container.querySelector("[data-slot='company-loading']");
    if (!slot) throw new Error("loading slot expected");
    expect(classes(slot)).toEqual(
      expect.arrayContaining(["w-(--alias-shell-header-control-size)", "sm:w-auto"]),
    );
  });
});
