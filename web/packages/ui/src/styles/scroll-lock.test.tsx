// The host's CSP refuses the <style> element of the Radix scroll lock; base.css has the rule instead (T09b).
import { readFileSync } from "node:fs";
import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { Drawer, DrawerContent } from "../components/Drawer";
import { renderWithI18n } from "../test/render";

const read = (file: string) => readFileSync(new URL(file, import.meta.url), "utf8");
const baseCss = read("./base.css");

describe("page scroll lock", () => {
  it("has a static rule for the attribute that an open sheet sets on the body", () => {
    const { unmount } = renderWithI18n(
      <Drawer open>
        <DrawerContent title="Fiche" />
      </Drawer>,
    );
    expect(screen.getByRole("dialog")).toBeTruthy();
    // The name comes from Radix: if an update changes it, the rule no longer applies.
    expect(document.body.hasAttribute("data-scroll-locked")).toBe(true);
    unmount();
    expect(document.body.hasAttribute("data-scroll-locked")).toBe(false);

    const rule = /body\[data-scroll-locked\]\s*\{([^}]*)\}/.exec(baseCss)?.[1];
    expect(rule).toMatch(/overflow:\s*hidden !important;/);
    // No layout jump: the space of the scrollbar stays, and no margin is added for it.
    expect(baseCss).toMatch(/html\s*\{[^}]*scrollbar-gutter:\s*stable;/);
    expect(rule).toMatch(/margin:\s*0 !important;/);
  });
});
