# ALIAS design tokens — DRAFT

Status: **DRAFT** (M1 T07a, 2026-11-29). Not final until the product owner approves the representative screens at the end of M1 (docs/design/DESIGN-BRIEF.md). Source of truth: `web/packages/ui/src/styles/tokens.css`; Tailwind mapping: `web/packages/ui/src/styles/theme.css`.

## Structure

| Layer | Naming | Used by | Example |
|---|---|---|---|
| 1. primitive | `--alias-<palette>-<step>`, `--alias-radius-<n>`, `--alias-duration-<n>` | semantic tokens only — never components | `--alias-sky-700: #0369a1` |
| 2. semantic | `--alias-color-*`, `--alias-radius-*`, `--alias-shadow-*`, `--alias-font-*`, `--alias-motion-*` | components, through Tailwind utilities (`bg-action`, `text-fg-muted`, `rounded-control`, `shadow-overlay`) | `--alias-color-action: var(--alias-sky-700)` |
| 3. component | `--alias-<component>-*` | one component, as `utility-(--alias-…)` | `h-(--alias-control-height-md)` |

- Light theme first. The semantic block is declared for `:root, [data-theme="light"]`; a dark theme later re-maps layer 2 under `[data-theme="dark"]` only (`@theme inline` makes utilities follow the re-mapped variables).
- The default Tailwind palette, fonts, radii and shadows are removed (`--color-*: initial` …). The `alias/design-tokens` ESLint rule also rejects palette utilities (`bg-red-500`), arbitrary colours (`bg-[#…]`) and arbitrary px/rem lengths (`p-[13px]`). The Tailwind spacing and type scales are kept.
- Arabic (`:root:lang(ar)`) switches `--alias-font-sans` to IBM Plex Sans Arabic first.

## Semantic colours (light) and contrast

Contrast ratios computed from the token values (WCAG 2.x formula) and asserted by `web/packages/ui/src/styles/tokens.test.ts` (text ≥ 4.5:1, non-text UI ≥ 3:1).

| Token | Value | Pair | Ratio | Requirement |
|---|---|---|---|---|
| `fg` | neutral-900 `#171d26` | on `surface` `#ffffff` / `canvas` `#f6f8fa` | 16.93 / 15.91 | text 4.5 |
| `fg-muted` | neutral-600 `#4f5b6b` | on `surface` / `canvas` | 6.91 / 6.49 | text 4.5 |
| `fg-subtle` | neutral-500 `#657385` | on `surface` | 4.83 | text 4.5 (placeholders, captions) |
| `fg-link` | sky-700 `#0369a1` | on `surface` | 5.93 | text 4.5 |
| `on-action` | white | on `action` sky-700 / `action-hover` sky-800 `#035a8a` | 5.93 / 7.41 | text 4.5 |
| `on-action` | white | on `action-danger` red-700 `#b42318` | 6.57 | text 4.5 |
| `on-selected` | sky-800 | on `selected` sky-100 `#e0f2fe` | 6.46 | text 4.5 (current navigation item) |
| `success-fg` / `success-bg` | `#116932` / `#ecfdf3` | | 6.44 | text 4.5 |
| `warning-fg` / `warning-bg` | `#93370d` / `#fffaeb` | | 7.21 | text 4.5 |
| `danger-fg` / `danger-bg` | `#b42318` / `#fef3f2` | | 6.05 | text 4.5 |
| `info-fg` / `info-bg` | `#4338ca` / `#eef2ff` | | 7.07 | text 4.5 |
| `border-input` | neutral-400 `#7c8797` | on `surface` | 3.64 | control boundary 3.0 (SC 1.4.11) |
| `focus` | sky-600 `#0284c7` | on `surface` / `canvas` | 4.10 / 3.85 | focus indicator 3.0 |
| `action` | sky-700 | on `surface` | 5.93 | UI component 3.0 |
| `accent` | sky-500 `#0ea5e9` | on `surface` | 2.77 | **decorative only** (brand mark); never text or the only cue |
| `border` | neutral-200 `#e1e6ec` | — | — | decorative dividers only |
| `overlay` | `rgb(13 17 23 / 0.48)` | — | — | modal backdrop |

Status colours are always paired with an icon and text (WCAG 1.4.1).

## Shape, elevation, typography, motion

| Token | Value | Use |
|---|---|---|
| `--alias-radius-control` | 0.375rem | buttons, inputs, menu items (`rounded-control`) |
| `--alias-radius-container` | 0.5rem | cards, tables, toasts (`rounded-container`) |
| `--alias-radius-overlay` | 0.75rem | dialogs (`rounded-overlay`) |
| `--alias-radius-round` | 9999px | pills, icon circles (`rounded-full`) |
| `--alias-shadow-raised` / `--alias-shadow-overlay` | soft two-layer shadows | cards / dialogs, drawers, menus, toasts |
| `--alias-font-latin` | Inter, IBM Plex Sans Arabic, system UI | French, English |
| `--alias-font-arabic` | IBM Plex Sans Arabic, Inter, system UI | Arabic |
| `--alias-motion-fast` / `--alias-motion-normal` | 120 ms / 200 ms | transitions; `prefers-reduced-motion` reduces all motion (base.css) |

## Component tokens

| Token | Value | Notes |
|---|---|---|
| `--alias-focus-ring-width` / `--alias-focus-ring-offset` | 2px / 2px | global `:focus-visible` outline in `--alias-color-focus` (base.css) |
| `--alias-control-height-sm` / `-md` / `-lg` | 2rem / 2.5rem / 3rem | target size ≥ 24 px (SC 2.5.8); default 40 px |
| `--alias-control-padding-x` | 0.875rem | medium button padding |
| `--alias-shell-header-height` | 3.5rem | AppShell header row |
| `--alias-shell-header-offset` | `var(--alias-shell-header-height)`; AppShell sets the measured header height (offline banner included) on `<html>` | `scroll-padding-block-start` with `--alias-scroll-padding-gap` (0.5rem) so focused elements are not hidden under the sticky header (WCAG 2.4.11); desktop navigation offset |
| `--alias-shell-nav-width` | 16rem | navigation column (≥ 1024 px) |
| `--alias-shell-content-max-width` | 90rem | content column (1440 px) |
| `--alias-dialog-width` / `--alias-drawer-width` / `--alias-toast-width` | 32rem / 30rem / 24rem | overlays (all capped to the viewport) |
| `--alias-overlay-viewport-gap` | 2rem | total gap between dialogs/menus and the viewport edges (1rem each side) |
| `--alias-table-row-height` / `--alias-table-header-bg` | 2.75rem / `surface-sunken` | DataTable |

## Responsive reference widths

1440 px (desktop: navigation column + table), 768 px (`md`, tablet: table, navigation in a drawer), 390 px (mobile: cards instead of the table, navigation in a drawer, compact header controls). Visual verification with Playwright screenshots at the three widths × three locales is part of T07b (AT-M1-12).

## Open points for the owner

- Accent and action hues (sky-500 brand accent, sky-700 actions) — confirm or replace with the final brand colours.
- Logo: `web/packages/ui/brand/Logo.tsx` is a text wordmark until the owner supplies artwork.
- Digits in Arabic: Latin by default (ADR-0009 open question).
