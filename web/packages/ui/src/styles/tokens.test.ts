import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";

const read = (file: string) => readFileSync(new URL(file, import.meta.url), "utf8");
const tokensCss = read("./tokens.css");
const themeCss = read("./theme.css");
const baseCss = read("./base.css");

// Resolves the light-theme custom properties of tokens.css (var() chains to the primitive hex values).
const declarations = new Map<string, string>();
for (const match of tokensCss.matchAll(/(--alias-[\w-]+)\s*:\s*([^;]+);/g)) {
  const [, name, value] = match;
  if (name && value && !declarations.has(name)) declarations.set(name, value.trim());
}

function resolve(name: string, depth = 0, scope?: ReadonlyMap<string, string>): string {
  const value = scope?.get(name) ?? declarations.get(name);
  if (value === undefined) throw new Error(`Unknown token ${name}`);
  const reference = /^var\((--alias-[\w-]+)\)$/.exec(value);
  // A scope re-maps semantic tokens to primitives; primitives always come from :root.
  if (reference?.[1] && depth < 10) return resolve(reference[1], depth + 1);
  return value;
}

/** Custom properties declared in the first block whose selector matches (e.g. `[data-surface="ink"]`). */
function block(selector: string): Map<string, string> {
  const start = tokensCss.indexOf(`${selector} {`);
  if (start < 0) throw new Error(`No block ${selector}`);
  const body = tokensCss.slice(start, tokensCss.indexOf("}", start));
  const scoped = new Map<string, string>();
  for (const match of body.matchAll(/(--alias-[\w-]+)\s*:\s*([^;]+);/g)) {
    const [, name, value] = match;
    if (name && value) scoped.set(name, value.trim());
  }
  return scoped;
}

const ink = block('[data-surface="ink"]');
const inkUntilMd = block('[data-surface="ink-until-md"]');
const compact = block('[data-density="compact"]');

function luminance(hex: string): number {
  const match = /^#([0-9a-f]{6})$/i.exec(hex);
  if (!match?.[1]) throw new Error(`Expected a #rrggbb colour, got ${hex}`);
  const channels = [0, 2, 4].map(
    (offset) => parseInt(match[1]?.slice(offset, offset + 2) ?? "", 16) / 255,
  );
  const [r = 0, g = 0, b = 0] = channels.map((c) =>
    c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4,
  );
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

/** WCAG 2.x contrast ratio between two semantic colour tokens (optionally inside a re-mapping scope). */
function contrast(
  foreground: string,
  background: string,
  scope?: ReadonlyMap<string, string>,
): number {
  const a = luminance(resolve(`--alias-color-${foreground}`, 0, scope));
  const b = luminance(resolve(`--alias-color-${background}`, 0, scope));
  return (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05);
}

describe("design tokens (DRAFT) — WCAG 2.2 AA contrast", () => {
  // Text: 4.5:1 (SC 1.4.3).
  it.each([
    ["fg", "canvas"],
    ["fg", "surface"],
    ["fg", "surface-sunken"],
    ["fg", "surface-hover"],
    ["fg", "selected"],
    ["fg-strong", "canvas"],
    ["fg-strong", "surface"],
    ["fg-strong", "surface-hover"],
    ["fg-strong", "surface-sunken"],
    ["fg-muted", "surface"],
    ["fg-muted", "canvas"],
    ["fg-muted", "surface-sunken"],
    ["fg-muted", "surface-hover"],
    ["fg-muted", "selected"],
    ["fg-subtle", "surface"],
    ["fg-subtle", "canvas"],
    ["fg-link", "surface"],
    ["fg-link", "canvas"],
    ["fg-link", "surface-hover"],
    ["fg-link-hover", "surface"],
    ["on-action", "action"],
    ["on-action", "action-hover"],
    ["on-action", "action-active"],
    ["on-action", "action-danger"],
    ["on-action", "action-danger-hover"],
    ["on-selected", "selected"],
    ["success-fg", "success-bg"],
    ["warning-fg", "warning-bg"],
    ["danger-fg", "danger-bg"],
    ["info-fg", "info-bg"],
    ["discovery-fg", "discovery-bg"],
    ["neutral-fg", "neutral-bg"],
    ["danger-fg", "surface"],
    ["danger-fg", "canvas"],
    ["on-ink", "ink"],
    ["on-ink", "ink-raised"],
    ["on-ink-muted", "ink"],
    ["on-ink-muted", "ink-raised"],
    ["on-ink-muted", "ink-pattern"],
    ["on-ink-muted", "ink-pattern-strong"],
    ["on-monogram", "monogram"],
    ["on-ink", "ink-pattern"],
  ])("text %s on %s >= 4.5:1", (foreground, background) => {
    expect(contrast(foreground, background)).toBeGreaterThanOrEqual(4.5);
  });

  // Non-text: control boundaries, focus indicator and action fills 3:1 (SC 1.4.11, 2.4.13 basis).
  it.each([
    ["border-input", "surface"],
    ["border-input", "canvas"],
    ["focus", "surface"],
    ["focus", "canvas"],
    ["border-input", "surface-hover"],
    ["focus", "surface-sunken"],
    ["focus", "surface-hover"],
    ["focus", "selected"],
    ["action", "surface"],
    ["action", "canvas"],
    ["focus-on-ink", "ink"],
    ["focus-on-ink", "ink-raised"],
    ["ink-border", "ink"],
    ["ink-border", "ink-raised"],
    ["border-input", "surface-sunken"],
    // Text and focus over the zellige lines of the ink band (review F5).
    ["focus-on-ink", "ink-pattern"],
    ["focus-on-ink", "ink-pattern-strong"],
    ["accent", "ink-pattern-strong"],
  ])("UI component %s on %s >= 3:1", (foreground, background) => {
    expect(contrast(foreground, background)).toBeGreaterThanOrEqual(3);
  });

  // Inside the ink band (header) the shared controls use the re-mapped semantic tokens.
  it.each([
    ["fg", "surface"],
    ["fg", "surface-hover"],
    ["fg-strong", "surface"],
    ["fg-muted", "surface"],
    ["fg-muted", "surface-hover"],
    ["fg-subtle", "surface"],
    ["fg-link", "surface"],
    ["on-action", "action"],
    ["on-action", "action-hover"],
  ])("ink band: text %s on %s >= 4.5:1", (foreground, background) => {
    expect(contrast(foreground, background, ink)).toBeGreaterThanOrEqual(4.5);
  });

  it.each([
    ["focus", "surface"],
    ["focus", "surface-hover"],
    ["border-input", "surface"],
    // Secondary button hover inside the band (review F4).
    ["border-input", "surface-hover"],
    ["border-input", "surface-sunken"],
    ["action", "surface"],
  ])("ink band: UI component %s on %s >= 3:1", (foreground, background) => {
    expect(contrast(foreground, background, ink)).toBeGreaterThanOrEqual(3);
  });

  it("re-maps the same tokens for the mobile-only ink band as for the ink band", () => {
    expect([...inkUntilMd]).toEqual([...ink]);
    expect(tokensCss).toMatch(/@media \(width < 48rem\)\s*\{\s*\[data-surface="ink-until-md"\]/);
  });

  it("compact density tightens rows and controls but keeps targets >= 24px (WCAG 2.5.8)", () => {
    const rem = (token: string, scope?: ReadonlyMap<string, string>) => {
      const value = resolve(token, 0, scope);
      const match = /^([\d.]+)rem$/.exec(value);
      if (!match?.[1]) throw new Error(`Expected rem, got ${value}`);
      return Number(match[1]) * 16;
    };
    expect(rem("--alias-table-row-height")).toBe(52);
    expect(rem("--alias-table-row-height", compact)).toBeLessThan(rem("--alias-table-row-height"));
    for (const token of [
      "--alias-table-row-height",
      "--alias-control-height-md",
      "--alias-shell-nav-item-height",
    ]) {
      expect(rem(token, compact)).toBeGreaterThanOrEqual(24);
      expect(rem(token)).toBeGreaterThanOrEqual(24);
    }
    // Only component tokens (layer 3) change with the density.
    for (const name of compact.keys()) expect(name).not.toMatch(/^--alias-color-/);
  });

  it("marks the tokens as draft until the owner approves the M1 screens", () => {
    expect(tokensCss).toMatch(/DRAFT/);
  });

  it("caps the company switcher name with defined component tokens, not raw widths (review F-R2-3)", () => {
    const switcher = read("../components/CompanySwitcher.tsx");
    const used = [...switcher.matchAll(/max-w-\((--alias-[\w-]+)\)/g)].map((match) => match[1]);
    // Round 4 (H1/L1): one cap from 640 px; below it the switcher shows the company monogram.
    expect(new Set(used)).toEqual(new Set(["--alias-company-switcher-name-max-width"]));
    for (const name of used) expect(declarations.has(name ?? "")).toBe(true);
    expect(switcher).not.toMatch(/max-w-\d/);
    expect(tokensCss).not.toMatch(/--alias-switcher-name-max-width/);
    expect(tokensCss).not.toMatch(/--alias-company-switcher-name-max-width-wide/);
  });

  it("gives every header control a 44 px target at every width and density (QA round 4 H1)", () => {
    const rem = (token: string) => {
      const match = /^([\d.]+)rem$/.exec(resolve(token));
      if (!match?.[1]) throw new Error(`Expected rem for ${token}`);
      return Number(match[1]) * 16;
    };
    // T09b: 2.75rem, capped by the viewport width for large text; at 320 px the cap is still above 44 px.
    const [, size, cap] =
      /^min\(([\d.]+)rem, ([\d.]+)vw\)$/.exec(resolve("--alias-shell-header-control-size")) ?? [];
    const control = Number(size) * 16;
    expect(control).toBeGreaterThanOrEqual(44);
    expect((Number(cap) / 100) * 320).toBeGreaterThanOrEqual(44);
    expect(compact.has("--alias-shell-header-control-size")).toBe(false);
    // The controls fit inside the band.
    expect(control).toBeLessThanOrEqual(rem("--alias-shell-header-height"));
    for (const file of [
      "../components/AppShell.tsx",
      "../components/CompanySwitcher.tsx",
      "../components/LanguageSwitcher.tsx",
      "../components/UserMenu.tsx",
    ]) {
      expect(read(file)).toMatch(/h-\(--alias-shell-header-control-size\)/);
      expect(read(file)).not.toMatch(/min-h-11/);
    }
  });

  it("caps the header menus with a defined width token that keeps the viewport gap (QA round 5 D1/D2)", () => {
    const menu = read("../components/menu.ts");
    expect(menu).toMatch(/max-w-\(--alias-menu-max-width\)/);
    expect(menu).toMatch(/max-h-\(--radix-dropdown-menu-content-available-height\)/);
    expect(menu).toMatch(/overflow-y-auto/);
    expect(menu).not.toMatch(/--alias-dialog-width/);
    expect(resolve("--alias-menu-max-width")).toBe(
      "min(calc(100vw - var(--alias-overlay-viewport-gap)), 20rem)",
    );
    expect(compact.has("--alias-menu-max-width")).toBe(false);
  });

  it("exposes only semantic tokens to Tailwind (default palette removed)", () => {
    expect(themeCss).toMatch(/--color-\*:\s*initial/);
    for (const match of themeCss.matchAll(/--color-[\w-]+:\s*var\((--alias-[\w-]+)\)/g)) {
      expect(match[1]).toMatch(/^--alias-color-/);
    }
  });

  it("defines one visible focus indicator for every focusable element", () => {
    expect(baseCss).toMatch(
      /:focus-visible\s*\{[^}]*outline:\s*var\(--alias-focus-ring-width\) solid var\(--alias-color-focus\)/,
    );
  });

  it("reduces motion when the user asks for it (WCAG 2.3.3)", () => {
    expect(baseCss).toMatch(
      /@media \(prefers-reduced-motion: reduce\)\s*\{[^]*animation-duration:\s*1ms !important[^]*transition-duration:\s*1ms !important/,
    );
  });

  it("keeps focused elements clear of the sticky header (review F5/N3, WCAG 2.4.11)", () => {
    expect(baseCss).toMatch(
      /scroll-padding-block-start:\s*calc\(\s*var\(--alias-shell-header-offset\) \+ var\(--alias-scroll-padding-gap\)\s*\)/,
    );
    // Default before AppShell publishes the measured height.
    expect(declarations.get("--alias-shell-header-offset")).toBe(
      "var(--alias-shell-header-height)",
    );
    expect(resolve("--alias-shell-header-offset")).toBe("4rem");
  });

  it("applies the Inter stylistic sets to Latin text only (review F13)", () => {
    expect(baseCss).toMatch(/html:not\(:lang\(ar\)\)\s*\{\s*font-feature-settings/);
  });
});
