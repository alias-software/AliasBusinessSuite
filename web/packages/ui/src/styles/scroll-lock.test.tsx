// The host's CSP refuses the <style> element of the Radix scroll lock; base.css has the rule instead (T09b).
import { readFileSync } from "node:fs";
import { screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { AppShell } from "../components/AppShell";
import { Drawer, DrawerContent } from "../components/Drawer";
import { OfflineBanner } from "../components/OfflineBanner";
import { PageHeader } from "../components/PageHeader";
import { PageScrollLock } from "../components/PageScrollLock";
import { ToastProvider } from "../components/Toast";
import { renderWithI18n } from "../test/render";

const read = (file: string) => readFileSync(new URL(file, import.meta.url), "utf8");
const baseCss = read("./base.css");
const root = document.documentElement;
const space = (side: "left" | "right") =>
  root.style.getPropertyValue(`--alias-scrollbar-space-${side}`);

afterEach(() => {
  vi.restoreAllMocks();
});

const page = (open: boolean) => (
  <>
    <PageScrollLock />
    <Drawer open={open}>
      <DrawerContent title="Fiche" />
    </Drawer>
  </>
);

describe("page scroll lock", () => {
  it("has a static rule for the attribute that an open sheet sets on the body", () => {
    const { unmount } = renderWithI18n(page(true));
    expect(screen.getByRole("dialog")).toBeTruthy();
    // The name comes from Radix: if an update changes it, the rule no longer applies.
    expect(document.body.hasAttribute("data-scroll-locked")).toBe(true);
    unmount();
    expect(document.body.hasAttribute("data-scroll-locked")).toBe(false);

    const rule = /body\[data-scroll-locked\]\s*\{([^}]*)\}/.exec(baseCss)?.[1];
    expect(rule).toMatch(/overflow:\s*hidden !important;/);
    // No layout jump: the body is padded by the space of the scrollbar, in place of the margin Radix adds.
    expect(rule).toMatch(/margin:\s*0 !important;/);
    expect(rule).toMatch(/padding:[^;]*--alias-scrollbar-space-right[^;]*-left[^;]*!important;/);
    // No strip beside the header: nothing is reserved while the page is not locked (E2E-3).
    expect(baseCss).not.toMatch(/scrollbar-gutter:/);
  });

  it.each([
    ["right", 0, "0px", "15px"],
    ["left", 15, "15px", "0px"],
  ])("keeps the space of a scrollbar at the %s while locked", async (_side, start, left, right) => {
    vi.spyOn(root, "clientWidth", "get").mockReturnValue(window.innerWidth - 15);
    vi.spyOn(root, "getBoundingClientRect").mockReturnValue(new DOMRect(start, 0, 0, 0));
    const { rerender } = renderWithI18n(page(false));
    expect(space("right")).toBe("");
    rerender(page(true));
    await waitFor(() => {
      expect([space("left"), space("right")]).toEqual([left, right]);
    });
    expect(document.body.style.overflow).toBe("");
    rerender(page(false));
    await waitFor(() => {
      expect([space("left"), space("right")]).toEqual(["", ""]);
    });
  });

  it("measures once for a second sheet, and keeps the space when one sheet replaces another", async () => {
    // As in a browser: the scrollbar is there unless the lock hides it.
    vi.spyOn(root, "clientWidth", "get").mockImplementation(() =>
      document.body.hasAttribute("data-scroll-locked") && document.body.style.overflow === ""
        ? window.innerWidth
        : window.innerWidth - 15,
    );
    const history: string[] = [];
    const observer = new MutationObserver(() => history.push(space("right")));
    observer.observe(root, { attributes: true, attributeFilter: ["style"] });
    const sheets = (first: boolean, second: boolean) => (
      <>
        <PageScrollLock />
        <Drawer open={first}>
          <DrawerContent title="Fiche" />
        </Drawer>
        <Drawer open={second}>
          <DrawerContent title="Aide" />
        </Drawer>
      </>
    );
    const { rerender } = renderWithI18n(sheets(true, false));
    await waitFor(() => {
      expect(space("right")).toBe("15px");
    });
    for (const [first, second] of [
      [true, true],
      [false, true],
      [true, false],
    ] as const) {
      rerender(sheets(first, second));
      await screen.findByRole("dialog", { name: second ? "Aide" : "Fiche" });
      expect(space("right")).toBe("15px");
    }
    expect(history).not.toContain("0px");
    rerender(sheets(false, false));
    await waitFor(() => {
      expect(space("right")).toBe("");
    });
    observer.disconnect();
  });

  it("continues the full-width bands under the scrollbar, and keeps the toasts beside it", () => {
    vi.spyOn(navigator, "onLine", "get").mockReturnValue(false);
    const { container } = renderWithI18n(
      <ToastProvider>
        <AppShell>
          <PageHeader title="Comptes" />
        </AppShell>
        <OfflineBanner />
      </ToastProvider>,
    );
    const classes = (element: Element | null | undefined) => [...(element?.classList ?? [])];
    expect(classes(screen.getByRole("banner"))).toContain("under-scrollbar");
    const offline = container.querySelectorAll('[role="status"] > div');
    expect(offline).toHaveLength(2);
    for (const banner of offline) {
      expect(classes(banner)).toContain("under-scrollbar");
      expect(classes(banner)).toContain("[--alias-band-color:var(--alias-color-warning-bg)]");
    }
    const title = screen.getByRole("heading", { level: 1 });
    expect(classes(title.closest("[data-surface]"))).toContain("max-md:under-scrollbar");
    const toasts = screen.getByRole("region", { name: /F8/ }).querySelector("ol");
    expect(classes(toasts)).toContain("beside-scrollbar");
    expect(classes(toasts)).toContain("max-w-(--alias-toast-region-width)");
    for (const name of ["under-scrollbar", "beside-scrollbar"]) {
      expect(baseCss).toContain(`@utility ${name} {`);
    }
  });
});
