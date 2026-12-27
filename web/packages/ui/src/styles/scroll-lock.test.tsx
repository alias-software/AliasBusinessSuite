// The host's CSP refuses the <style> element of the Radix scroll lock; base.css has the rule instead (T09b).
import { readFileSync } from "node:fs";
import { screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { Drawer, DrawerContent } from "../components/Drawer";
import { PageScrollLock } from "../components/PageScrollLock";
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
});
