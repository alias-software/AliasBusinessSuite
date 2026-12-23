// Médina restyle (owner decision D-26): density preference, user menu, amounts, badges, monograms, page
// header and the ink header band.
import { act, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { TriangleAlert } from "lucide-react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { Logo } from "../../brand/Logo";
import { expectNoSeriousA11yViolations } from "../test/axe";
import { renderWithI18n } from "../test/render";
import { Amount } from "./Amount";
import { AppShell } from "./AppShell";
import { Badge } from "./Badge";
import { DataTable } from "./DataTable";
import { densityStorageKey, useDensity } from "./density-context";
import { DensityProvider } from "./DensityProvider";
import { DrawerContent, Drawer } from "./Drawer";
import { initialsOf } from "./initials";
import { LanguageSwitcher } from "./LanguageSwitcher";
import { Monogram } from "./Monogram";
import { PageHeader } from "./PageHeader";
import { UserMenu } from "./UserMenu";
import { ZelligeLattice, ZelligeStrip } from "./Zellige";

beforeEach(() => {
  window.localStorage.clear();
});

afterEach(() => {
  vi.restoreAllMocks();
  document.documentElement.removeAttribute("data-density");
});

function Probe() {
  const { density, setDensity } = useDensity();
  return (
    <button
      type="button"
      onClick={() => {
        setDensity(density === "compact" ? "comfortable" : "compact");
      }}
    >
      {density}
    </button>
  );
}

describe("DensityProvider", () => {
  it("defaults to comfortable and remembers the choice per user", async () => {
    const user = userEvent.setup();
    const { unmount } = renderWithI18n(
      <DensityProvider userId="u-1">
        <Probe />
      </DensityProvider>,
    );
    expect(screen.getByRole("button").textContent).toBe("comfortable");
    expect(document.documentElement.dataset["density"]).toBe("comfortable");
    await user.click(screen.getByRole("button"));
    expect(screen.getByRole("button").textContent).toBe("compact");
    expect(document.documentElement.dataset["density"]).toBe("compact");
    expect(window.localStorage.getItem(densityStorageKey("u-1"))).toBe("compact");
    unmount();
    expect(document.documentElement.dataset["density"]).toBeUndefined();

    // Same user later: compact again; another user: their own default.
    const again = renderWithI18n(
      <DensityProvider userId="u-1">
        <Probe />
      </DensityProvider>,
    );
    expect(screen.getByRole("button").textContent).toBe("compact");
    again.rerender(
      <DensityProvider userId="u-2">
        <Probe />
      </DensityProvider>,
    );
    expect(screen.getByRole("button").textContent).toBe("comfortable");
  });

  it("keys the preference by user id, or per browser before sign-in", () => {
    expect(densityStorageKey("42")).toBe("alias.ui.density:42");
    expect(densityStorageKey()).toBe("alias.ui.density");
  });

  it("ignores invalid stored values and falls back to the default", () => {
    window.localStorage.setItem(densityStorageKey("u-1"), "tiny");
    renderWithI18n(
      <DensityProvider userId="u-1" defaultDensity="compact">
        <Probe />
      </DensityProvider>,
    );
    expect(screen.getByRole("button").textContent).toBe("compact");
  });

  it("keeps working for the session when storage throws", async () => {
    const user = userEvent.setup();
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => {
      throw new Error("SecurityError");
    });
    vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
      throw new Error("QuotaExceededError");
    });
    renderWithI18n(
      <DensityProvider userId="u-1">
        <Probe />
      </DensityProvider>,
    );
    expect(screen.getByRole("button").textContent).toBe("comfortable");
    await user.click(screen.getByRole("button"));
    expect(screen.getByRole("button").textContent).toBe("compact");
  });

  it("throws a clear error when useDensity is used outside the provider", () => {
    vi.spyOn(console, "error").mockImplementation(() => undefined);
    expect(() => renderWithI18n(<Probe />)).toThrow(/inside <DensityProvider>/);
  });
});

describe("UserMenu — density toggle", () => {
  it("switches to compact with the keyboard only and the shell follows (data-density)", async () => {
    const user = userEvent.setup();
    renderWithI18n(
      <DensityProvider userId="u-7">
        <AppShell
          productName="CRM"
          headerEnd={
            <UserMenu user={{ name: "Yasmine Benali", detail: "Responsable commerciale" }} />
          }
        >
          <h1>Comptes</h1>
        </AppShell>
      </DensityProvider>,
    );
    const shell = screen.getByRole("banner").parentElement;
    expect(shell?.dataset["density"]).toBe("comfortable");

    const trigger = screen.getByRole("button", {
      name: "YB – Yasmine Benali, Responsable commerciale, menu utilisateur",
    });
    trigger.focus();
    await user.keyboard("{Enter}");
    const menu = screen.getByRole("menu");
    expect(within(menu).getByText("Densité d'affichage")).toBeTruthy();
    const comfortable = within(menu).getByRole("menuitemradio", { name: /Confortable/ });
    expect(comfortable.getAttribute("aria-checked")).toBe("true");
    await expectNoSeriousA11yViolations(menu);

    await user.keyboard("{ArrowDown}{ArrowDown}{Enter}");
    expect(screen.queryByRole("menu")).toBeNull();
    expect(shell?.dataset["density"]).toBe("compact");
    expect(window.localStorage.getItem(densityStorageKey("u-7"))).toBe("compact");
    // Focus returns to the trigger.
    expect(document.activeElement).toBe(trigger);
  });

  it("is a 'Display preferences' button before sign-in, translated in Arabic", async () => {
    const user = userEvent.setup();
    renderWithI18n(
      <DensityProvider>
        <UserMenu />
      </DensityProvider>,
      { locale: "ar" },
    );
    const trigger = screen.getByRole("button", { name: "تفضيلات العرض" });
    await user.click(trigger);
    const menu = screen.getByRole("menu");
    expect(menu.closest("[dir]")?.getAttribute("dir")).toBe("rtl");
    expect(within(menu).getByRole("menuitemradio", { name: /مضغوط/ })).toBeTruthy();
    await expectNoSeriousA11yViolations();
  });
});

describe("AppShell — Médina ink band", () => {
  it("renders the header as the ink band with the zellige lattice and names the product", async () => {
    renderWithI18n(
      <AppShell productName="CRM" headerEnd={<LanguageSwitcher />}>
        <h1>Comptes</h1>
      </AppShell>,
    );
    const header = screen.getByRole("banner");
    expect(header.dataset["surface"]).toBe("ink");
    // Decorative motif: hidden from assistive technology, at the end edge (mirrors with the layout).
    const lattice = header.querySelector("svg[aria-hidden='true']");
    expect(lattice?.getAttribute("class")).toMatch(/\bend-0\b/);
    // Label in name (WCAG 2.5.3): the visible "ALIAS CRM" is part of the link's name.
    const home = screen.getByRole("link", { name: "ALIAS CRM — accueil" });
    // The words must be separated in the text (axe label-content-name-mismatch, review F1; the rule
    // cannot see layout in jsdom, so it is asserted here).
    const visible = home.textContent.replace(/\s+/g, " ").trim();
    expect(visible).toBe("ALIAS CRM");
    expect(home.getAttribute("aria-label")?.startsWith(visible)).toBe(true);
    await expectNoSeriousA11yViolations();
  });

  it("marks the current page with weight and a filled diamond, not colour alone", () => {
    renderWithI18n(
      <AppShell
        navigation={[
          { id: "accounts", label: "Comptes", href: "/accounts", current: true },
          { id: "contacts", label: "Contacts", href: "/contacts" },
        ]}
      >
        <h1>Comptes</h1>
      </AppShell>,
    );
    const nav = screen.getByRole("navigation", { name: "Navigation principale" });
    const current = within(nav).getByRole("link", { name: "Comptes" });
    expect(current.className).toMatch(/aria-\[current=page\]:font-bold/);
    expect(current.querySelector("span[aria-hidden='true']")?.className).toMatch(
      /group-aria-\[current=page\]:bg-fg-link/,
    );
  });
});

describe("Amount", () => {
  it("isolates the amount left-to-right inside Arabic text, same format as in French", () => {
    renderWithI18n(
      <p>
        <Amount value={4862300} />
      </p>,
      { locale: "ar" },
    );
    const amount = screen.getByText("4.862.300 MAD");
    expect(amount.tagName).toBe("BDI");
    expect(amount.getAttribute("dir")).toBe("ltr");
    expect(amount.className).toMatch(/\btabular-nums\b/);
    expect(amount.className).toMatch(/\bwhitespace-nowrap\b/);
  });

  it("shows decimals only for fractional amounts", () => {
    renderWithI18n(<Amount value={612400.5} />);
    expect(screen.getByText("612.400,50 MAD")).toBeTruthy();
  });
});

describe("Badge", () => {
  it("always pairs the status text with an icon (WCAG 1.4.1)", async () => {
    renderWithI18n(
      <ul>
        <li>
          <Badge tone="success">Client actif</Badge>
        </li>
        <li>
          <Badge tone="warning" icon={TriangleAlert}>
            À risque
          </Badge>
        </li>
      </ul>,
    );
    for (const text of ["Client actif", "À risque"]) {
      const badge = screen.getByText(text).parentElement;
      expect(badge?.querySelector("svg[aria-hidden='true']")).toBeTruthy();
    }
    expect(screen.getByText("Client actif").parentElement?.className).toMatch(/bg-success-bg/);
    await expectNoSeriousA11yViolations();
  });
});

describe("Monogram", () => {
  it.each([
    ["Sahara Emballages SA", "SE"],
    ["Coopérative Souss Primeurs", "CS"],
    ["  rif plastiques  ", "RP"],
    ["Fès", "F"],
    ["Société d'Études", "SD"],
    ["شركة الأطلس", "شا"],
    ["", ""],
  ])("initials of %j are %j", (name, initials) => {
    expect(initialsOf(name)).toBe(initials);
  });

  it("is decorative, arch-shaped for organisations and round for people", () => {
    renderWithI18n(
      <div>
        <Monogram name="Sahara Emballages SA" />
        <Monogram name="Yasmine Benali" shape="round" size="md" />
      </div>,
    );
    const [arch, round] = Array.from(document.querySelectorAll("span[aria-hidden='true']"));
    expect(arch?.textContent).toBe("SE");
    expect(arch?.className).toMatch(/rounded-t-\[calc\(var\(--alias-arch-w\)\/2\)\]/);
    expect(arch?.className).toMatch(/rounded-b-arch-foot/);
    expect(round?.textContent).toBe("YB");
    expect(round?.className).toMatch(/\brounded-full\b/);
  });
});

describe("PageHeader", () => {
  it("renders the page h1, its description and actions; mobile ink band via tokens", async () => {
    renderWithI18n(
      <PageHeader
        title="Comptes clients"
        description="214 comptes suivis"
        actions={<button type="button">Nouveau compte</button>}
      />,
    );
    const heading = screen.getByRole("heading", { level: 1, name: "Comptes clients" });
    const header = heading.closest("[data-surface]");
    expect(header?.getAttribute("data-surface")).toBe("ink-until-md");
    expect(screen.getByText("214 comptes suivis")).toBeTruthy();
    expect(screen.getByRole("button", { name: "Nouveau compte" })).toBeTruthy();
    await expectNoSeriousA11yViolations();
  });
});

describe("DataTable — mobile cards", () => {
  it("renders custom card content with renderCard", () => {
    renderWithI18n(
      <DataTable
        caption="Comptes"
        columns={[{ id: "name", header: "Compte", cell: (row: { name: string }) => row.name }]}
        data={[{ name: "Sahara Emballages SA" }]}
        getRowId={(row) => row.name}
        renderCard={(row) => <strong>{`Carte ${row.name}`}</strong>}
      />,
    );
    const list = screen.getByRole("list", { name: "Comptes" });
    expect(within(list).getByText("Carte Sahara Emballages SA")).toBeTruthy();
    // The table keeps the regular cell.
    expect(within(screen.getByRole("table")).getByText("Sahara Emballages SA")).toBeTruthy();
  });
});

describe("Zellige motifs and brand mark", () => {
  it("are hidden from assistive technology and use unique pattern ids", () => {
    renderWithI18n(
      <div>
        <ZelligeLattice />
        <ZelligeLattice />
        <ZelligeStrip />
      </div>,
    );
    const svgs = Array.from(document.querySelectorAll("svg"));
    expect(svgs).toHaveLength(3);
    for (const svg of svgs) expect(svg.getAttribute("aria-hidden")).toBe("true");
    const ids = Array.from(document.querySelectorAll("pattern")).map((p) => p.id);
    expect(new Set(ids).size).toBe(ids.length);
    for (const id of ids) expect(id).toMatch(/^[\w-]+$/);
    // The lattice fade mirrors in right-to-left layouts.
    expect(svgs[0]?.getAttribute("class")).toMatch(/rtl:-scale-x-100/);
  });

  it("keeps the wordmark text 'ALIAS' with a decorative arch mark", () => {
    renderWithI18n(<Logo />);
    const mark = document.querySelector("span[aria-hidden='true']");
    expect(mark?.className).toMatch(/bg-accent/);
    expect(screen.getByText("ALIAS")).toBeTruthy();
  });

  it("draws the drawer's top zellige strip", async () => {
    renderWithI18n(
      <Drawer open>
        <DrawerContent title="Sahara Emballages SA">
          <p>Détails</p>
        </DrawerContent>
      </Drawer>,
    );
    const dialog = screen.getByRole("dialog", { name: "Sahara Emballages SA" });
    expect(dialog.querySelector("svg[aria-hidden='true'] pattern")).toBeTruthy();
    await act(async () => {
      await Promise.resolve();
    });
    await expectNoSeriousA11yViolations(dialog);
  });
});
