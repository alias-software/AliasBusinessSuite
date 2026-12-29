import { useFormatters } from "@alias/i18n";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { expectNoSeriousA11yViolations } from "../test/axe";
import { renderWithI18n } from "../test/render";
import { Amount } from "./Amount";
import { DataTable, type DataTableColumn } from "./DataTable";
import { EmptyState } from "./EmptyState";
import { Pagination } from "./Pagination";

// Sample rows for tests only (no fake data in production code).
interface Account {
  readonly id: string;
  readonly name: string;
  readonly city: string;
  readonly balance: number;
}

const accounts: readonly Account[] = [
  { id: "a1", name: "Atlas Distribution", city: "Casablanca", balance: 12500.5 },
  { id: "a2", name: "Rif Industrie", city: "Tanger", balance: 980 },
];

function Balance({ value }: { readonly value: number }) {
  return <>{useFormatters().currency(value)}</>;
}

const columns: readonly DataTableColumn<Account>[] = [
  { id: "name", header: "Nom", cell: (row) => row.name, primary: true },
  { id: "city", header: "Ville", cell: (row) => row.city },
  { id: "balance", header: "Solde", cell: (row) => <Balance value={row.balance} />, align: "end" },
];

describe("DataTable", () => {
  it("renders a semantic table with caption, column headers and end-aligned amounts", async () => {
    renderWithI18n(
      <DataTable columns={columns} data={accounts} getRowId={(row) => row.id} caption="Comptes" />,
    );
    const table = screen.getByRole("table", { name: "Comptes" });
    const headers = within(table).getAllByRole("columnheader");
    expect(headers.map((header) => header.textContent)).toEqual(["Nom", "Ville", "Solde"]);
    expect(headers.every((header) => header.getAttribute("scope") === "col")).toBe(true);
    expect(headers[2]?.className).toMatch(/\btext-end\b/);
    const rows = within(table).getAllByRole("row");
    expect(rows).toHaveLength(3);
    expect(rows[1]?.textContent).toMatch(/Atlas Distribution.*Casablanca.*12\D500,50\s?MAD/);
    await expectNoSeriousA11yViolations();
  });

  it("renders the same rows as cards on mobile (header labels as field names)", () => {
    renderWithI18n(
      <DataTable columns={columns} data={accounts} getRowId={(row) => row.id} caption="Comptes" />,
    );
    const list = screen.getByRole("list", { name: "Comptes" });
    expect(list.className).toMatch(/\bmd:hidden\b/);
    const cards = within(list).getAllByRole("listitem");
    expect(cards).toHaveLength(2);
    const firstCard = cards[0] ?? list;
    expect(within(firstCard).getByText("Atlas Distribution")).toBeTruthy();
    expect(within(firstCard).getByText("Ville")).toBeTruthy();
    // The table itself is hidden below the tablet width (by the wrapper around the scroller, R4-N2).
    expect(screen.getByRole("table").parentElement?.parentElement?.className).toMatch(
      /\bhidden\b.*\bmd:block\b/,
    );
  });

  it("shows the loading state (busy, announced, skeleton rows)", async () => {
    const { container } = renderWithI18n(
      <DataTable
        columns={columns}
        data={[]}
        getRowId={(row) => row.id}
        caption="Comptes"
        loading
      />,
    );
    const status = screen.getByRole("status");
    // Set after a short delay, not together with the region (review round 3 L-1).
    await waitFor(() => {
      expect(status.textContent).toBe("Chargement des données…");
    });
    // aria-busy marks the table area only, never the live region (review F3).
    expect(status.closest("[aria-busy]")).toBeNull();
    expect(container.querySelector("[aria-busy='true']")?.querySelector("table")).not.toBeNull();
  });

  it("shows the empty state when there is no data", () => {
    renderWithI18n(
      <DataTable
        columns={columns}
        data={[]}
        getRowId={(row) => row.id}
        caption="Comptes"
        empty={<EmptyState title="Aucun compte" />}
      />,
    );
    expect(screen.queryByRole("table")).toBeNull();
    expect(screen.getByRole("heading", { name: "Aucun compte" })).toBeTruthy();
  });

  it("formats amounts in Arabic with Latin digits and stays logical in RTL", () => {
    renderWithI18n(
      <DataTable columns={columns} data={accounts} getRowId={(row) => row.id} caption="الحسابات" />,
      { locale: "ar" },
    );
    const table = screen.getByRole("table", { name: "الحسابات" });
    const cells = within(table).getAllByRole("cell");
    expect(cells[2]?.textContent).toContain("د.م.");
    expect(cells[2]?.textContent).not.toMatch(/[٠-٩]/);
    expect(cells[0]?.className).toMatch(/\btext-start\b/);
  });
});

describe("Pagination", () => {
  it("navigates with the keyboard and disables the ends", async () => {
    const user = userEvent.setup();
    const onPageChange = vi.fn();
    renderWithI18n(
      <Pagination page={1} pageCount={7} total={135} pageSize={20} onPageChange={onPageChange} />,
    );
    const nav = screen.getByRole("navigation", { name: "Pagination" });
    expect(nav.textContent).toContain("Page 1 sur 7");
    expect(nav.textContent).toContain("1–20 sur 135");
    const previous = screen.getByRole<HTMLButtonElement>("button", { name: "Page précédente" });
    expect(previous.getAttribute("aria-disabled")).toBe("true");
    await user.click(previous);
    expect(onPageChange).not.toHaveBeenCalled();
    // The click focused "previous" (aria-disabled buttons stay focusable); Tab moves to "next".
    expect(document.activeElement).toBe(previous);
    await user.tab();
    expect(document.activeElement).toBe(screen.getByRole("button", { name: "Page suivante" }));
    await user.keyboard("{Enter}");
    expect(onPageChange).toHaveBeenCalledWith(2);
    await expectNoSeriousA11yViolations();
  });

  it("mirrors the chevrons in RTL and formats numbers for the locale", () => {
    const { container } = renderWithI18n(
      <Pagination page={7} pageCount={7} total={1350} pageSize={200} onPageChange={vi.fn()} />,
      { locale: "ar" },
    );
    expect(screen.getByRole("navigation", { name: "ترقيم الصفحات" }).textContent).toContain(
      "الصفحة 7 من 7",
    );
    expect(
      screen.getByRole("button", { name: "الصفحة التالية" }).getAttribute("aria-disabled"),
    ).toBe("true");
    const icons = [...container.querySelectorAll("svg")];
    expect(icons).toHaveLength(2);
    expect(
      icons.every((icon) => (icon.getAttribute("class") ?? "").includes("rtl:-scale-x-100")),
    ).toBe(true);
  });
});

describe("Amount with the decimal string of the API (TD-06)", () => {
  it.each([
    ["fr", "999.999.999.999.999,99 MAD"],
    ["en", "999,999,999,999,999.99 MAD"],
    ["ar", "999.999.999.999.999,99 MAD"],
  ] as const)("shows every digit, left-to-right (%s)", (locale, text) => {
    renderWithI18n(<Amount value="999999999999999.9900" />, { locale });
    expect(screen.getByText(text).getAttribute("dir")).toBe("ltr");
  });
});
