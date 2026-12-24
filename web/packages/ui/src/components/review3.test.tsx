// Review of the Médina restyle (1d4a17a..dd02800): table end-edge fade (F1), responsive columns (F1),
// user menu name order (F7).
import { act, fireEvent, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { renderWithI18n } from "../test/render";
import { DataTable, type DataTableColumn } from "./DataTable";
import { DensityProvider } from "./DensityProvider";
import { UserMenu } from "./UserMenu";

interface Row {
  readonly id: string;
  readonly name: string;
  readonly ice: string;
}
const columns: readonly DataTableColumn<Row>[] = [
  { id: "name", header: "Compte", cell: (r) => r.name },
  { id: "ice", header: "ICE", cell: (r) => r.ice, hideBelow: "wide" },
];
const rows: readonly Row[] = [{ id: "1", name: "Atlas", ice: "000000000000001" }];

class ResizeObserverMock {
  static readonly instances: ResizeObserverMock[] = [];
  constructor(readonly callback: ResizeObserverCallback) {
    ResizeObserverMock.instances.push(this);
  }
  observe(): void {
    return undefined;
  }
  unobserve(): void {
    return undefined;
  }
  disconnect(): void {
    return undefined;
  }
  trigger(): void {
    this.callback([], this);
  }
}

afterEach(() => {
  vi.unstubAllGlobals();
});

function overflowing(element: HTMLElement, scrollWidth: number, clientWidth: number) {
  Object.defineProperty(element, "scrollWidth", { configurable: true, value: scrollWidth });
  Object.defineProperty(element, "clientWidth", { configurable: true, value: clientWidth });
}

function scroller(container: HTMLElement): HTMLElement {
  const element = container.querySelector("table")?.parentElement;
  if (!element) throw new Error("table scroller not found");
  return element;
}

const fade = (container: HTMLElement) => container.querySelector("[data-alias-scroll-fade]");

describe("F1 — end-edge fade while the table scrolls", () => {
  it.each([
    ["fr", 400],
    ["ar", -400],
  ] as const)(
    "%s: shows a decorative fade at the end edge until scrolled to the end",
    (locale, endScrollLeft) => {
      ResizeObserverMock.instances.length = 0;
      vi.stubGlobal("ResizeObserver", ResizeObserverMock);
      const { container } = renderWithI18n(
        <DataTable columns={columns} data={rows} getRowId={(r) => r.id} caption="Comptes" />,
        { locale },
      );
      const element = scroller(container);
      expect(fade(container)).toBeNull();

      overflowing(element, 1000, 600);
      act(() => {
        for (const observer of ResizeObserverMock.instances) observer.trigger();
      });
      const edge = fade(container);
      expect(edge?.getAttribute("aria-hidden")).toBe("true");
      // Inside the 1px border, on the logical end side (right in French, left in Arabic).
      expect(edge?.className).toMatch(/\bend-px\b/);
      expect(edge?.className).toMatch(/ltr:bg-linear-to-l/);
      expect(edge?.className).toMatch(/rtl:bg-linear-to-r/);

      // Scrolled to the end (negative scrollLeft in right-to-left layouts): no fade.
      element.scrollLeft = endScrollLeft;
      fireEvent.scroll(element);
      expect(fade(container)).toBeNull();

      element.scrollLeft = 0;
      fireEvent.scroll(element);
      expect(fade(container)).not.toBeNull();
    },
  );
});

describe("R4-N1 — the fade stays off a classic scrollbar track", () => {
  it("ends above the scrollbar (border + track), and at the border with overlay scrollbars", () => {
    ResizeObserverMock.instances.length = 0;
    vi.stubGlobal("ResizeObserver", ResizeObserverMock);
    const { container } = renderWithI18n(
      <DataTable columns={columns} data={rows} getRowId={(r) => r.id} caption="Comptes" />,
    );
    const element = scroller(container);
    overflowing(element, 1000, 600);
    // 1px borders + a 15px track: offsetHeight 300, clientHeight 283.
    Object.defineProperty(element, "offsetHeight", { configurable: true, value: 300 });
    Object.defineProperty(element, "clientHeight", { configurable: true, value: 283 });
    act(() => {
      for (const observer of ResizeObserverMock.instances) observer.trigger();
    });
    const edge = fade(container) as HTMLElement | null;
    expect(edge?.style.insetBlockEnd).toBe("16px");
    expect(edge?.className).toMatch(/\brounded-se-container\b/);

    Object.defineProperty(element, "clientHeight", { configurable: true, value: 298 });
    act(() => {
      for (const observer of ResizeObserverMock.instances) observer.trigger();
    });
    const overlay = fade(container) as HTMLElement | null;
    expect(overlay?.style.insetBlockEnd).toBe("1px");
    expect(overlay?.className).toMatch(/\brounded-e-container\b/);
  });
});

describe("F1 — columns hidden below a width", () => {
  it("hides the header and cells below the breakpoint, keeps them in the mobile cards", () => {
    renderWithI18n(
      <DataTable columns={columns} data={rows} getRowId={(r) => r.id} caption="Comptes" />,
    );
    const header = screen.getByRole("columnheader", { name: "ICE" });
    expect(header.className).toMatch(/\bhidden\b/);
    expect(header.className).toMatch(/\bwide:table-cell\b/);
    const cell = screen.getAllByText("000000000000001")[0]?.closest("td");
    expect(cell?.className).toMatch(/\bwide:table-cell\b/);
    // Mobile card: the field is still listed.
    const list = screen.getByRole("list", { name: "Comptes" });
    expect(list.textContent).toContain("000000000000001");
  });
});

describe("F7 — user menu trigger name starts with the visible name", () => {
  it("reads the user's name first, then the menu purpose", () => {
    renderWithI18n(
      <DensityProvider>
        <UserMenu user={{ name: "Yasmine Benali", detail: "Responsable commerciale" }} />
      </DensityProvider>,
    );
    // Round 5 D3/D5: below 1024 px the visible initials come first; separators between the parts.
    expect(
      screen.getByRole("button", {
        name: "YB – Yasmine Benali, Responsable commerciale, menu utilisateur",
      }),
    ).toBeTruthy();
  });
});
