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

function resolve(name: string, depth = 0): string {
  const value = declarations.get(name);
  if (value === undefined) throw new Error(`Unknown token ${name}`);
  const reference = /^var\((--alias-[\w-]+)\)$/.exec(value);
  if (reference?.[1] && depth < 10) return resolve(reference[1], depth + 1);
  return value;
}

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

/** WCAG 2.x contrast ratio between two semantic colour tokens. */
function contrast(foreground: string, background: string): number {
  const a = luminance(resolve(`--alias-color-${foreground}`));
  const b = luminance(resolve(`--alias-color-${background}`));
  return (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05);
}

describe("design tokens (DRAFT) — WCAG 2.2 AA contrast", () => {
  // Text: 4.5:1 (SC 1.4.3).
  it.each([
    ["fg", "canvas"],
    ["fg", "surface"],
    ["fg", "surface-sunken"],
    ["fg-muted", "surface"],
    ["fg-muted", "canvas"],
    ["fg-muted", "surface-sunken"],
    ["fg-subtle", "surface"],
    ["fg-link", "surface"],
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
    ["danger-fg", "surface"],
  ])("text %s on %s >= 4.5:1", (foreground, background) => {
    expect(contrast(foreground, background)).toBeGreaterThanOrEqual(4.5);
  });

  // Non-text: control boundaries, focus indicator and action fills 3:1 (SC 1.4.11, 2.4.13 basis).
  it.each([
    ["border-input", "surface"],
    ["border-input", "canvas"],
    ["focus", "surface"],
    ["focus", "canvas"],
    ["action", "surface"],
    ["action", "canvas"],
  ])("UI component %s on %s >= 3:1", (foreground, background) => {
    expect(contrast(foreground, background)).toBeGreaterThanOrEqual(3);
  });

  it("marks the tokens as draft until the owner approves the M1 screens", () => {
    expect(tokensCss).toMatch(/DRAFT/);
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
    expect(resolve("--alias-shell-header-offset")).toBe("3.5rem");
  });

  it("applies the Inter stylistic sets to Latin text only (review F13)", () => {
    expect(baseCss).toMatch(/html:not\(:lang\(ar\)\)\s*\{\s*font-feature-settings/);
  });
});
