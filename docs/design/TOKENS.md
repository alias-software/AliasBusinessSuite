# ALIAS design tokens — DRAFT (direction B "Médina")

Status: **DRAFT** (M1 T07a). Visual direction **B — Médina**, chosen by the product owner (Control Room D-26, answered 2026-11-30); reference mockups in [medina/](medina/README.md). Not final until the product owner approves the representative screens at the end of M1 (docs/design/DESIGN-BRIEF.md). Source of truth: `web/packages/ui/src/styles/tokens.css`; Tailwind mapping: `web/packages/ui/src/styles/theme.css`.

## Direction in one paragraph

Limestone page, warm-white sheets and sand wells; ink navy for the header band, headings, amounts and primary actions; sky only on navy (brand mark, focus on the band). The one bold element is the **ink header band with a zellige lattice at its end edge**; the arch (Moroccan doorway) shapes the brand mark, organisation monograms and state icons. Zellige appears only at edges (header band, mobile page header, drawer top strip), never behind data. Everything else stays quiet: hairlines, 10/14/16 px radii, ink-tinted shadows, Inter + IBM Plex Sans Arabic (self-hosted).

## Structure

| Layer | Naming | Used by | Example |
|---|---|---|---|
| 1. primitive | `--alias-<palette>-<step>`, `--alias-radius-<n>`, `--alias-duration-<n>` | semantic tokens only — never components | `--alias-ink-900: #13294b` |
| 2. semantic | `--alias-color-*`, `--alias-radius-*`, `--alias-shadow-*`, `--alias-font-*`, `--alias-motion-*` | components, through Tailwind utilities (`bg-action`, `text-fg-strong`, `rounded-control`) | `--alias-color-action: var(--alias-ink-900)` |
| 3. component | `--alias-<component>-*` | one component, as `utility-(--alias-…)` | `h-(--alias-table-row-height)` |

- Light theme first; a dark theme re-maps layer 2 under `[data-theme="dark"]` only (`@theme inline` makes utilities follow re-mapped variables).
- **Ink band scope** — `[data-surface="ink"]` (AppShell header) re-maps layer 2 to light-on-navy, so the shared controls (ghost/secondary buttons, menu triggers, inputs) need no "on dark" variants. `[data-surface="ink-until-md"]` applies the same re-mapping below 48 rem only (PageHeader on mobile). The test asserts both blocks are identical.
- **Density scope** — `[data-density="compact"]` re-maps layer 3 only (rows, controls, spacing). See "Density".
- The default Tailwind palette, fonts, radii and shadows are removed (`--color-*: initial` …). The `alias/design-tokens` ESLint rule rejects palette utilities, arbitrary colours and arbitrary px/rem lengths. The Tailwind spacing and type scales are kept.
- Arabic (`:root:lang(ar)`) switches `--alias-font-sans` to IBM Plex Sans Arabic first.

## Primitives (layer 1)

| Palette | Steps |
|---|---|
| ink (navy) | 200 `#c9d6e8` · 400 `#5a78a6` · 600 `#2b4a78` · 700 `#25436f` · 800 `#1b3560` · 900 `#13294b` · 950 `#0e1f3a` |
| night (text) | 700 `#2f3a4c` · 900 `#172238` |
| sky | 100 `#e0f2fe` · 300 `#7dd3fc` · 400 `#38bdf8` · 700 `#0369a1` · 800 `#075985` |
| sand (limestone) | 0 `#fffefb` · 50 `#f6f3ee` · 100 `#f1eee8` · 150 `#ece6dc` · 200 `#e9e4da` · 300 `#ddd6c9` · 400 `#9c907b` · 500 `#8c806b` · 600 `#6b6457` · 700 `#5e584d` · 800 `#3d3a33` |
| status | green 50 `#e3f1e7` / 200 `#b7dcc2` / 800 `#1b5e36` · blue 50 `#e0f0fb` / 200 `#b3d7f0` / 800 `#0b5583` · violet 50 `#ece9f7` / 200 `#cdc6ec` / 800 `#4a3a8f` · ochre 50 `#fbebd9` / 200 `#f0cfa8` / 800 `#8a3b0a` · stone 100 `#ece8e1` / 300 `#d6cfc3` / 800 `#575046` · red 50 `#fcebe9` / 200 `#f4c7c2` / 700 `#b42318` / 800 `#912018` |
| white | `#ffffff` |

The `-200` status borders are decorative (toasts, offline banner) and were chosen for this restyle; the mockups do not show them.

## Semantic colours (light) and contrast

Ratios computed from the token values (WCAG 2.x formula) and asserted by `web/packages/ui/src/styles/tokens.test.ts` (text ≥ 4.5:1, non-text UI ≥ 3:1).

| Token | Value | Pair | Ratio | Requirement |
|---|---|---|---|---|
| `canvas` | sand-100 `#f1eee8` (limestone) | — | — | page |
| `surface` | sand-0 `#fffefb` | — | — | sheets, cards, menus, drawers |
| `surface-hover` | sand-50 `#f6f3ee` | — | — | table header row, row hover, filter wells |
| `surface-sunken` | sand-200 `#e9e4da` | — | — | ghost hover, skeletons, segmented control well |
| `fg` | night-900 `#172238` | on surface / canvas / sunken | 15.75 / 13.71 / 12.53 | text 4.5 |
| `fg-strong` | ink-900 `#13294b` | on surface / canvas | 14.39 / 12.54 | headings, amounts, current nav item |
| `fg-muted` | sand-700 `#5e584d` | on surface / canvas / sunken / selected | 6.99 / 6.09 / 5.56 / 6.14 | text 4.5 |
| `fg-subtle` | sand-600 `#6b6457` | on surface / canvas | 5.81 / 5.06 | placeholders |
| `fg-link` / `fg-link-hover` | sky-700 `#0369a1` / sky-800 `#075985` | on surface / canvas | 5.88 / 5.12 · 7.50 / 6.53 | text 4.5 |
| `action` (primary) | ink-900 | `on-action` white on it | 14.52 | text 4.5 |
| `action-hover` / `-active` | ink-800 / ink-950 | white on them | 12.18 / 16.46 | text 4.5 |
| `action-danger` (+hover) | red-700 / red-800 | white | 6.57 / 8.66 | text 4.5 |
| `selected` / `on-selected` | sky-100 / ink-900 | | 12.65 | text 4.5 |
| `focus` | sky-700 | on surface / canvas / sunken | 5.88 / 5.12 / 4.68 | focus indicator 3.0 |
| `border-input` | sand-500 `#8c806b` | on surface / canvas / surface-hover / sunken | 3.85 / 3.35 / 3.50 / 3.06 | control boundary 3.0 (SC 1.4.11) |
| `border` / `border-subtle` | sand-300 `#ddd6c9` / sand-150 `#ece6dc` | — | — | decorative hairlines / row dividers |
| `border-strong` | sand-400 `#9c907b` | — | — | decorative marker outline (nav diamonds) |
| `accent` | sky-400 `#38bdf8` | on ink | 6.78 | **decorative**, on ink only (2.1:1 on light) |
| `success-fg/bg` (actif) | `#1b5e36` / `#e3f1e7` | | 6.67 | text 4.5 |
| `info-fg/bg` (négociation) | `#0b5583` / `#e0f0fb` | | 6.82 | text 4.5 |
| `discovery-fg/bg` (prospect) | `#4a3a8f` / `#ece9f7` | | 7.66 | text 4.5 |
| `warning-fg/bg` (à risque) | `#8a3b0a` / `#fbebd9` | | 6.64 | text 4.5 |
| `neutral-fg/bg` (inactif) | `#575046` / `#ece8e1` | | 6.51 | text 4.5 |
| `danger-fg/bg` | `#b42318` / `#fcebe9` | | 5.70 | text 4.5 |
| `monogram` / `on-monogram` | sand-200 / ink-900 | | 11.46 | text 4.5 (kept on the ink band too) |
| `overlay` | `rgb(19 41 75 / 0.32)` | — | — | modal backdrop |

Status is always an icon plus text (Badge, toasts, states): never colour alone (WCAG 1.4.1).

### Ink band (`[data-surface="ink"]`, header)

Both ink scopes (`[data-surface="ink"]` and `[data-surface="ink-until-md"]` below 768 px) re-map layer 2 through the semantic ink tokens (`--alias-color-ink`, `-ink-raised`, `-on-ink`, `-on-ink-muted`, `-ink-border`, `-focus-on-ink`), never through primitives directly, so a later palette change is made in one place.

| Re-mapped token | Value | Pair | Ratio |
|---|---|---|---|
| `surface` / `surface-hover`, `surface-sunken` | ink-900 / ink-800 | — | — |
| `fg`, `fg-strong` | white | on ink-900 / ink-800 | 14.52 / 12.18 |
| `fg-muted`, `fg-subtle` | ink-200 `#c9d6e8` | on ink-900 / ink-800 | 9.86 / 8.27 |
| `fg-link` | sky-400 | on ink-900 | 6.78 |
| `border`, `border-input` (`ink-border`) | ink-300 `#6a87b4` | on ink-900 / ink-800 (hover) | 3.97 / 3.33 |
| `focus` | sky-400 | on ink-900 / ink-800 | 6.78 / 5.68 |
| `action` / `action-hover` | sky-400 / sky-300 | `on-action` ink-900 on them | 6.78 / 8.71 |

Zellige lines (`ink-pattern` ink-700 `#25436f`, `ink-pattern-strong` ink-600 `#2b4a78`) are decorative; over them white text stays at 9.95:1 or more, `on-ink-muted` at 6.76 / 6.06 and the sky-400 focus ring / accent at 4.64 / 4.17 (all asserted in `tokens.test.ts`). The mockup's ink-400 control border (2.71:1 on ink-800) was replaced by ink-300 so a hovered control keeps 3:1.

**Rule — no control relies on the lattice as its background.** The ink-300 control border is only 2.72:1 against an ink-700 lattice line and 2.44:1 against ink-600, so: bordered controls on the band have an opaque fill (secondary buttons and the company switcher fill with `surface` = ink-900, so the lattice never shows inside them), the border's 3:1 is measured against the fill and the plain band (3.97, hover 3.33), and every header control is also identified by its text or icon (SC 1.4.11 does not depend on where a 1 px lattice line touches the border). Do not place borderless or transparent controls whose boundary matters over the lattice; the lattice stays decorative (`aria-hidden`, fading out towards the start).

## Shape, elevation, typography, motion

| Token | Value | Use |
|---|---|---|
| `--alias-radius-control` | 0.625rem (10 px) | buttons, inputs, menu items, nav items |
| `--alias-radius-container` | 0.875rem (14 px) | table sheet, cards, menus, toasts |
| `--alias-radius-overlay` | 1rem (16 px) | dialogs, floating drawer |
| `--alias-radius-arch-foot` | 0.3125rem (5 px) | lower corners of arches (`rounded-b-arch-foot`) |
| arch shape | `archShapeClassName` (`ui/src/components/arch.ts`) | width `--alias-arch-w` (set per element), height 1.15 × width, top radius = width / 2 |
| `--alias-shadow-raised` / `--alias-shadow-overlay` | ink-tinted (`rgb(19 41 75 / …)`) | current nav item, segmented control / dialogs, drawers, menus |
| `--alias-font-latin` / `--alias-font-arabic` | Inter / IBM Plex Sans Arabic, self-hosted | French, English / Arabic |
| page title | `--alias-page-title-size` 1.75rem, bold, tracking tight, `fg-strong` | PageHeader ≥ 768 px (1.5rem on mobile) |
| `--alias-motion-fast` / `-normal` | 120 / 200 ms | transitions; `prefers-reduced-motion` reduces all motion (base.css) |

## Component tokens and density

| Token | Comfortable (default) | Compact | Notes |
|---|---|---|---|
| `--alias-table-row-height` | 3.25rem (52 px) | 2.25rem (36 px) | DataTable rows |
| `--alias-table-header-height` | 2.5rem | 2.25rem | header row |
| `--alias-table-cell-padding-x` | 1rem (0.75rem below 96rem / 1536 px) | 0.75rem | keeps the account list inside the sheet at 1280 / 1440 px |
| `--alias-control-height-md` | 2.5rem (40 px) | 2.25rem (36 px) | buttons, inputs (≥ 24 px, SC 2.5.8) |
| `--alias-shell-nav-item-height` | 2.5rem | 2.25rem | navigation items |
| `--alias-shell-content-padding-block` | 1.5rem | 1rem | content top/bottom padding |
| `--alias-card-padding` / `--alias-card-gap` | 0.875rem / 0.625rem | 0.625rem / 0.375rem | mobile cards |
| `--alias-monogram-sm` (+ `-font`) | 1.875rem (0.71875rem) | 1.5rem (0.625rem) | table monograms |

Unchanged by density: `--alias-control-height-sm` 2rem, `-lg` 2.75rem, `--alias-control-padding-x` 1rem, `--alias-shell-header-height` **4rem** (minimum: the header grows to two rows with large text; offset rules as before: `--alias-shell-header-offset` defaults to it; AppShell publishes the measured height incl. the offline banner), `--alias-shell-nav-width` 14.5rem, `--alias-shell-content-max-width` 90rem, `--alias-zellige-band-width` 35rem (max 60 % of the header), `--alias-logo-mark-width` 1.625rem, `--alias-table-header-bg` (`surface-hover`), `--alias-table-header-font` 0.8125rem, `--alias-monogram-md` 2.125rem, `--alias-monogram-lg` 3.5rem, `--alias-state-icon-size` 3rem, `--alias-dialog-width` 32rem, `--alias-drawer-width` 30.5rem, `--alias-drawer-inset` 0.75rem (floating drawer ≥ 768 px), `--alias-drawer-body-min-height` 12rem (minimum height of the content; a shorter sheet scrolls as a whole), `--alias-toast-width` 24rem, `--alias-toast-region-width` (`--alias-toast-width` plus the space of the scrollbar while the page is locked, see "Page scroll lock"), `--alias-menu-max-width` min(100vw − `--alias-overlay-viewport-gap`, 20rem) (dropdown menus: header switchers and user menu; long item text wraps, QA round 5 D2), `--alias-menu-min-width` min(14rem, `--alias-menu-max-width`), `--alias-overlay-viewport-gap` 2rem, `--alias-table-name-max-width` 22rem (cap of a primary name column such as the account name; long names truncate with the full name in `title`), `--alias-company-switcher-name-max-width` 12rem (active company name in the switcher from 640 px, truncated with the full name in `title`), `--alias-shell-brand-min-width` 5rem (below it, the header controls take a second row), `--alias-shell-header-control-size` min(2.75rem, 22vw) (44 × 44 px target of every header control — menu button, company switcher, language switcher, user menu — at every width and density), focus ring 2 px + 2 px offset.

**How density works.** `DensityProvider` (`@alias/ui`) holds the choice (`comfortable` default, `compact`), remembers it per user in `localStorage` under `alias.ui.density:<userId>` (or `alias.ui.density` before sign-in) — a display preference only, never a token; reads/writes are wrapped in try/catch and fall back to the default for the session. AppShell sets `data-density` on its root and the provider also sets it on `<html>` (portalled drawers and menus follow). Components read **CSS tokens only**; no component branches on the density in JS. The toggle is in the header's `UserMenu` ("Densité d'affichage": Confortable / Compact), fully keyboard operable. Pages may hide secondary lines in compact with the `in-data-[density=compact]:` variant.

## Amount format (owner decisions D-26, D-28)

`formatAmount(amount, currency = "MAD", locale = "fr")` in `@alias/i18n` (also `useFormatters().amount`, which passes the active locale) and the `Amount` component in `@alias/ui`. D-28: separators follow the locale, the ISO code `MAD` follows the number in every locale, digits are always Latin.

| Locale | Whole | With centimes | Negative |
|---|---|---|---|
| fr, ar | `4.862.300 MAD` | `4.862.300,50 MAD` | `-1.500,50 MAD` |
| en | `4,862,300 MAD` | `4,862,300.50 MAD` | `-1,500.50 MAD` |

- Two decimals only when the amount rounded to the centime has a fractional part (`1234.004` → `1.234 MAD`); never `-0`.
- Inputs must already be rounded to the centime (decimal amounts from the API); binary half-centimes round as the float is stored (`1.005` → `1 MAD`, `2.675` → `2,68 MAD`; pinned in tests).
- Non-finite amounts, amounts whose centime count is not finite (e.g. `1e307`) and invalid currency codes throw `RangeError`.
- Deterministic: Intl (`en`, `nu-latn`) supplies digits and grouping positions, the separators are mapped in code (no dependency on the runtime's CLDR/ICU data — fr-FR's narrow no-break space or ar-MA's `د.م.` never appear). Exact strings are tested.
- `Amount` renders `<bdi dir="ltr">` with tabular digits and no wrapping, so it keeps its order inside Arabic text.

`formatCurrency` (Intl currency style per locale) is unchanged and still available.

## Deviations from the mockups

| Mockup | Implemented | Why |
|---|---|---|
| input border `#9c907b` | `#8c806b` (sand-500) | `#9c907b` is 2.71:1 on limestone and 2.84:1 on sand-50; controls need 3:1 (SC 1.4.11). `#9c907b` kept as the decorative `border-strong` |
| arabic amounts `4.862.300 د.م.` | `4.862.300 MAD` | owner decisions D-26 / D-28 (ISO code everywhere; fr/ar `4.862.300,50`, en `4,862,300.50`) |
| mobile bottom tab bar with central "new" arch button | not in T07a | D-28: T07b adds a bottom tab bar (4 main sections + "Plus" opening the navigation drawer); T07a keeps the drawer |
| header global search, notifications bell, sidebar "Sage X3 connecté" card, saved-view counts in the nav | not in the shell | D-28: added in T07b/T08 when their APIs exist; the fixture shows the visual vocabulary only |
| sticky selection checkboxes in the table | not added | no multi-select feature yet |
| ICE numbers and "Tanger Med Logistique SARL" | `000000000000001`… and "Noria Logistique Nord SARL" | fixture and mockup copies use clearly fictional identifiers (review SR-3) |

## Responsive reference widths

1440 px (navigation column + table), 768 px (`md`: table, navigation in a drawer, page header on limestone), 390 px (cards instead of the table, navigation in a drawer, the page header continues the ink band). Screenshots of the dev-only fixture at the three widths are produced in T07a (see the handover); browser-level Playwright tests remain T07b–T09.

Table behaviour between those widths:

- Breakpoint `wide` = 90rem (1440 px) in `theme.css`, next to Tailwind's `md`/`lg`/`xl`/`2xl`. Breakpoint `2xs` = 16rem: see "Large text" below.
- `DataTableColumn.hideBelow` (`"lg" | "xl" | "wide" | "2xl"`) hides a secondary column's header and cells below that width; the field stays in the mobile card. The account list hides ICE below `wide`, so the list fits the sheet at 1280 and 1440 px in fr/en/ar (measured `scrollWidth <= clientWidth`).
- When the table still scrolls (768 px), it becomes a focusable named region and a decorative end-edge fade (`data-alias-scroll-fade`, `aria-hidden`) shows on the logical end side (right in fr/en, left in ar) until the user scrolls to the end.
- Short columns (city, stage, dates, amounts) do not wrap.

Header band between those widths (T08 QA round 4, H1/L1; measured in Chromium at 320/390/640/768/1440 px, fr and ar):

- Every header control is a 44 × 44 px target (`--alias-shell-header-control-size`). The row is never `overflow-hidden`: the end-side group (company, language, user) does not shrink; the brand link is the only item that shrinks.
- Below 640 px (`sm`): the brand shows the arch mark and the product name ("CRM"), not the "ALIAS" wordmark (the link's name stays "ALIAS CRM — accueil"); the company switcher shows the active company's arch monogram (initials), its full name in the accessible name and the menu (no tooltip below 640 px; round 5 L-2); a single company shows the same monogram, not a one-letter name. The user menu shows the round monogram (person) below 1024 px. Arch = organisation, round = person.
- From 640 px: company icon + name (capped by `--alias-company-switcher-name-max-width`) + chevron. From 768 px (`md`): the language switcher also shows the language name. From 1024 px (`lg`): the user's name and role; no menu button.
- Accessible names (WCAG 2.5.3, QA round 5 D3/D5): each header control's name starts with its visible text at every width. Company: "AD – Atlas Démo SARL, changer de société" below 640 px, "Atlas Démo SARL, changer de société" from 640 px. User: "NB – Nadia Berrada, Commercial, menu utilisateur" below 1024 px, without the initials from 1024 px. Language: "Français, changer de langue". The initials prefix is a visually hidden span hidden (`display: none`) at the breakpoint where the name becomes visible; no `title` on the buttons (it would become the description).
- Header menus (QA round 5 D1, WCAG 1.4.10): `max-h-(--radix-dropdown-menu-content-available-height)` + `overflow-y-auto`, so at 320 × 200 CSS px (400 % zoom) every item, including sign-out, can be scrolled to and reached by keyboard. Company names wrap in the menu (no truncation): below 640 px it is the only place the full active name is shown.
- Header menus keep 12 px from the screen edge (`menuCollisionPadding`), the padding of the header on a phone.
- A name without a letter or digit has no initials: the monogram shows a building (arch) or person (round) icon instead (round 5 L-3).

Page scroll lock (T09d; an open sheet or dialog, not the header menus, which leave the page scrollable):

- No space is reserved for the scrollbar: it would show as a pale strip beside the header. While the page is locked the scrollbar goes, and `PageScrollLock` (rendered once, at the root of the app) publishes the space it took as `--alias-scrollbar-space-left` / `-right`. `base.css` pads the body by it, so the page does not move and the overlay covers the whole window.
- `under-scrollbar` (utility): a full-width band continues under that space (header, offline banner, page header on a phone). A band of another colour than `surface` sets `--alias-band-color`.
- `beside-scrollbar` (utility): an element fixed to the edge of the window stays in place (toasts).

Focus after a page change (T09d): the list keeps its place in the page and receives the focus, and the announcer says the new page. After a mouse click there is no ring; after the keyboard, the normal focus ring surrounds the list.

Large text (T09b, WCAG 1.4.4; measured in Chromium with the browser's text size at 200 %, at 320, 390, 768 and 1440 px, in fr, en and ar):

- Media queries follow the browser's text size, so a 390 px phone at 200 % is only about 12rem wide. Breakpoint `2xs` (16rem) is never reached at the normal text size. Below it, sheets hide their decorative monogram, and sheets and toasts use smaller paddings.
- **Two-row header:** when the brand would be narrower than `--alias-shell-brand-min-width`, the company, language and user controls take a second row. Nothing leaves the screen, and the published header offset follows. The `22vw` cap of the control size acts only here: 70 px at 320 px, so three controls fit in the row.
- Buttons are as wide as their text and wrap only when their container is narrower. Badges wrap too, except in a table.
- Phone cards show the full account name and city, wrapped.

## Open points for the owner

- Logo: `web/packages/ui/brand/Logo.tsx` is the text wordmark with the Médina arch mark until the owner supplies artwork.
- Digits in Arabic: Latin (ADR-0009 default; amounts always Latin per D-26/D-28).
