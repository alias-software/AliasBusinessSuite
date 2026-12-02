// Review round 2 (T07a): announcer ownership (R2-1) and placement outside aria-hidden subtrees (N1),
// DataTable first-load announcement (N2), measured sticky-header offset (N3), inactive hover styles (N7),
// the asChild aria-disabled guard (R2-2) and the overflow-only table scroller (N6/R2-4).
import { createI18n, I18nProvider } from "@alias/i18n";
import { act, fireEvent, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { renderToStaticMarkup } from "react-dom/server";
import { afterEach, describe, expect, it, vi } from "vitest";
import { uiResources } from "../i18n";
import { renderWithI18n } from "../test/render";
import { AnnouncerProvider } from "./Announcer";
import { announceDelayMs } from "./announcer-context";
import { AppShell } from "./AppShell";
import { Button } from "./Button";
import { DataTable, type DataTableColumn } from "./DataTable";
import { Drawer, DrawerContent } from "./Drawer";
import { LoadingState } from "./Skeleton";

interface Row {
  readonly id: string;
  readonly name: string;
}
const columns: readonly DataTableColumn<Row>[] = [
  { id: "name", header: "Nom", cell: (r) => r.name },
];
const rows: readonly Row[] = [{ id: "1", name: "Atlas" }];

const announcerRegion = () => document.querySelector<HTMLElement>("[data-alias-announcer]");

/** Longer than the announcer's clear-then-set delay. */
const settle = () =>
  act(async () => {
    await new Promise((resolve) => setTimeout(resolve, 120));
  });

/** ResizeObserver test double: records observers so a test can trigger their callbacks. */
class ResizeObserverMock {
  static readonly instances: ResizeObserverMock[] = [];
  readonly targets: Element[] = [];
  disconnected = false;
  constructor(readonly callback: ResizeObserverCallback) {
    ResizeObserverMock.instances.push(this);
  }
  observe(target: Element): void {
    this.targets.push(target);
  }
  unobserve(): void {
    return undefined;
  }
  disconnect(): void {
    this.disconnected = true;
  }
  trigger(): void {
    this.callback([], this);
  }
}

function mockResizeObserver(): typeof ResizeObserverMock.instances {
  ResizeObserverMock.instances.length = 0;
  vi.stubGlobal("ResizeObserver", ResizeObserverMock);
  return ResizeObserverMock.instances;
}

afterEach(() => {
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

describe("R2-1 — a LoadingState only clears its own announcement", () => {
  function Two({ showFirst }: { readonly showFirst: boolean }) {
    return (
      <AnnouncerProvider>
        {showFirst ? <LoadingState label="Chargement des comptes…" /> : null}
        <LoadingState label="Chargement des contacts…" />
      </AnnouncerProvider>
    );
  }

  it("keeps the other LoadingState's message when one unmounts", async () => {
    const { rerender } = renderWithI18n(<Two showFirst />);
    await waitFor(() => {
      expect(announcerRegion()?.textContent).toBe("Chargement des contacts…");
    });
    rerender(<Two showFirst={false} />);
    await settle();
    expect(announcerRegion()?.textContent).toBe("Chargement des contacts…");
  });

  it("clears the message when its owner unmounts", async () => {
    const { rerender } = renderWithI18n(
      <AnnouncerProvider>
        <LoadingState label="Chargement des contacts…" />
      </AnnouncerProvider>,
    );
    await waitFor(() => {
      expect(announcerRegion()?.textContent).toBe("Chargement des contacts…");
    });
    rerender(
      <AnnouncerProvider>
        <p>Contenu</p>
      </AnnouncerProvider>,
    );
    await settle();
    expect(announcerRegion()?.textContent).toBe("");
  });
});

describe("N1 — the announcer stays outside aria-hidden subtrees", () => {
  it("is rendered in document.body and announces a LoadingState inside an open Drawer", async () => {
    const { container } = renderWithI18n(
      <AnnouncerProvider>
        <main>Contenu</main>
        <Drawer open>
          <DrawerContent title="Filtres">
            <LoadingState label="Chargement des filtres…" />
          </DrawerContent>
        </Drawer>
      </AnnouncerProvider>,
    );
    // The modal hides the rest of the page from assistive technology…
    await waitFor(() => {
      expect(container.closest("[aria-hidden=true]")).not.toBeNull();
    });
    const region = announcerRegion();
    // …but not the announcer, which is a direct child of <body>, outside the app root.
    expect(region?.parentElement).toBe(document.body);
    expect(container.contains(region)).toBe(false);
    expect(region?.closest("[aria-hidden=true]")).toBeNull();
    await waitFor(() => {
      expect(region?.textContent).toBe("Chargement des filtres…");
    });
  });

  // Review round 3 (Nit-2): the portalled region is outside any lang/dir wrapper of the app, so it carries
  // the locale itself (needed when I18nProvider does not sync <html>).
  it.each([
    ["ar", "rtl"],
    ["fr", "ltr"],
  ] as const)("carries lang=%s and dir=%s from the locale", (locale, direction) => {
    renderWithI18n(
      <AnnouncerProvider>
        <p>Contenu</p>
      </AnnouncerProvider>,
      { locale },
    );
    expect(announcerRegion()?.getAttribute("lang")).toBe(locale);
    expect(announcerRegion()?.getAttribute("dir")).toBe(direction);
  });

  it("removes the region with the provider", () => {
    const { unmount } = renderWithI18n(
      <AnnouncerProvider>
        <p>Contenu</p>
      </AnnouncerProvider>,
    );
    expect(announcerRegion()).not.toBeNull();
    unmount();
    expect(announcerRegion()).toBeNull();
  });
});

describe("N2 — DataTable first load is announced", () => {
  it("server-renders the fallback status region empty", () => {
    const i18n = createI18n({ locale: "fr", resources: [uiResources] });
    const markup = renderToStaticMarkup(
      <I18nProvider i18n={i18n}>
        <DataTable columns={columns} data={[]} getRowId={(r) => r.id} caption="Comptes" loading />
      </I18nProvider>,
    );
    const initialStatus = new DOMParser()
      .parseFromString(markup, "text/html")
      .querySelector('[role="status"]');
    expect(initialStatus).not.toBeNull();
    expect(initialStatus?.textContent).toBe("");
  });

  // Review round 3 (L-1): a passive effect can run before paint after a discrete event, so the text is
  // set after a delay, never in the frame that inserts the region.
  it("sets the fallback text only after a delay, and nothing when loading ends or it unmounts first", () => {
    vi.useFakeTimers();
    try {
      const table = (loading: boolean) => (
        <DataTable
          columns={columns}
          data={[]}
          getRowId={(r) => r.id}
          caption="Comptes"
          loading={loading}
        />
      );
      const { rerender, unmount } = renderWithI18n(table(true));
      const status = screen.getByRole("status");
      expect(status.textContent).toBe("");
      act(() => {
        vi.advanceTimersByTime(announceDelayMs);
      });
      expect(status.textContent).toBe("Chargement des données…");

      rerender(table(false));
      expect(status.textContent).toBe("");
      rerender(table(true));
      rerender(table(false));
      act(() => {
        vi.advanceTimersByTime(announceDelayMs);
      });
      expect(status.textContent).toBe("");

      rerender(table(true));
      unmount();
      expect(vi.getTimerCount()).toBe(0);
    } finally {
      vi.useRealTimers();
    }
  });

  it("announces through the app announcer when there is one, and clears it when loading ends", async () => {
    const table = (loading: boolean) => (
      <AnnouncerProvider>
        <DataTable
          columns={columns}
          data={rows}
          getRowId={(r) => r.id}
          caption="Comptes"
          loading={loading}
        />
      </AnnouncerProvider>
    );
    const { rerender } = renderWithI18n(table(true));
    // Only the app's persistent region: no second status region inserted with the table.
    expect(screen.getAllByRole("status")).toEqual([announcerRegion()]);
    expect(announcerRegion()?.textContent).toBe("");
    await waitFor(() => {
      expect(announcerRegion()?.textContent).toBe("Chargement des données…");
    });
    rerender(table(false));
    await settle();
    expect(announcerRegion()?.textContent).toBe("");
  });
});

describe("N3 — the sticky header publishes its real height", () => {
  it("sets --alias-shell-header-offset from the measured header (offline banner included)", () => {
    const observers = mockResizeObserver();
    const { unmount } = renderWithI18n(
      <AppShell>
        <p>Contenu</p>
      </AppShell>,
    );
    const header = screen.getByRole("banner");
    const observer = observers.find((o) => o.targets.includes(header));
    expect(observer).toBeDefined();
    const root = document.documentElement;
    // jsdom has no layout (height 0): nothing is published, the CSS default applies.
    expect(root.style.getPropertyValue("--alias-shell-header-offset")).toBe("");

    vi.spyOn(header, "getBoundingClientRect").mockReturnValue({ height: 105 } as DOMRect);
    act(() => {
      observer?.trigger();
    });
    expect(root.style.getPropertyValue("--alias-shell-header-offset")).toBe("105px");

    unmount();
    expect(observer?.disconnected).toBe(true);
    expect(root.style.getPropertyValue("--alias-shell-header-offset")).toBe("");
  });
});

describe("N7 — inactive buttons keep their background on hover", () => {
  it.each([
    ["primary", "bg-action"],
    ["secondary", "bg-surface"],
    ["ghost", "bg-transparent"],
    ["danger", "bg-action-danger"],
  ] as const)("%s with aria-disabled keeps %s", (variant, background) => {
    renderWithI18n(
      <Button variant={variant} aria-disabled>
        Enregistrer
      </Button>,
    );
    const classes = screen.getByRole("button", { name: "Enregistrer" }).className.split(" ");
    expect(classes).toContain(background);
    expect(classes).toContain(`aria-disabled:hover:${background}`);
    expect(classes).toContain(`aria-disabled:active:${background}`);
    expect(classes).toContain(`disabled:hover:${background}`);
  });
});

describe("R2-2 — Button asChild honours aria-disabled", () => {
  it("ignores activation of an aria-disabled link (click and Enter)", async () => {
    const user = userEvent.setup();
    const onClick = vi.fn();
    const onChildClick = vi.fn();
    renderWithI18n(
      <Button asChild aria-disabled onClick={onClick}>
        <a href="#suite" onClick={onChildClick}>
          Suite
        </a>
      </Button>,
    );
    const link = screen.getByRole("link", { name: "Suite" });
    expect(link.getAttribute("aria-disabled")).toBe("true");
    // fireEvent returns false when the default action (navigation) was prevented.
    expect(fireEvent.click(link)).toBe(false);
    link.focus();
    await user.keyboard("{Enter}");
    expect(onClick).not.toHaveBeenCalled();
    expect(onChildClick).not.toHaveBeenCalled();
    expect(document.activeElement).toBe(link);
  });

  it("activates normally without aria-disabled", () => {
    const onClick = vi.fn();
    const onChildClick = vi.fn((event: { preventDefault: () => void }) => {
      event.preventDefault();
    });
    renderWithI18n(
      <Button asChild onClick={onClick}>
        <a href="#suite" onClick={onChildClick}>
          Suite
        </a>
      </Button>,
    );
    fireEvent.click(screen.getByRole("link", { name: "Suite" }));
    expect(onChildClick).toHaveBeenCalledOnce();
    expect(onClick).toHaveBeenCalledOnce();
  });
});

describe("N6/R2-4 — the table scroller is a focusable region only when it overflows", () => {
  function scroller(container: HTMLElement): HTMLElement {
    const element = container.querySelector("table")?.parentElement;
    if (!element) throw new Error("table scroller not found");
    return element;
  }

  it("is a plain container without overflow and becomes a named, focusable region when it overflows", async () => {
    const user = userEvent.setup();
    const observers = mockResizeObserver();
    const { container } = renderWithI18n(
      <DataTable columns={columns} data={rows} getRowId={(r) => r.id} caption="Comptes" />,
    );
    const element = scroller(container);
    expect(element.getAttribute("tabindex")).toBeNull();
    expect(element.getAttribute("role")).toBeNull();
    expect(element.getAttribute("aria-label")).toBeNull();
    expect(screen.queryByRole("region", { name: "Comptes" })).toBeNull();

    const observer = observers.find((o) => o.targets.includes(element));
    expect(observer).toBeDefined();
    vi.spyOn(element, "scrollWidth", "get").mockReturnValue(900);
    vi.spyOn(element, "clientWidth", "get").mockReturnValue(600);
    act(() => {
      observer?.trigger();
    });
    const region = screen.getByRole("region", { name: "Comptes" });
    expect(region).toBe(element);
    expect(region.getAttribute("tabindex")).toBe("0");
    await user.tab();
    expect(document.activeElement).toBe(region);

    vi.spyOn(element, "scrollWidth", "get").mockReturnValue(600);
    act(() => {
      observer?.trigger();
    });
    expect(element.getAttribute("tabindex")).toBeNull();
    expect(screen.queryByRole("region", { name: "Comptes" })).toBeNull();
  });
});
