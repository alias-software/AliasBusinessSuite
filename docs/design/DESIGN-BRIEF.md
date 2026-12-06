# ALIAS design brief (D-14, 2026-11-25)

Status: **draft direction**. Tokens and components are not final, and the design is not extended to other products, until the owner approves the representative screens at the end of M1.

Visual direction (D-26, 2026-11-30): **B — Médina** — limestone and sand surfaces, ink-navy header band with a zellige lattice at its edge, arch-shaped monograms, sky only on navy. Mockups: [medina/](medina/README.md); tokens: [TOKENS.md](TOKENS.md). Owner decisions with it: amounts as `4.862.300 MAD`; comfortable rows by default with a per-user compact mode.

## Identity
- Brand name: **ALIAS** only — never "ALIAS Informatique".
- Character: modern, premium, professional enterprise software. Calm and dense enough for daily ERP-adjacent work; no decorative gimmicks.
- Logo: replaceable shared brand asset (`web/packages/ui/brand/`), with a text wordmark placeholder until the owner supplies one.

## Foundations
- Colour: sky-blue brand accent; separate accessible action colours (primary action contrast ≥ 4.5:1 for text, 3:1 for UI components); neutral backgrounds; semantic success/warning/danger/info distinct from the accent.
- Typography: **Inter** (Latin) and **IBM Plex Sans Arabic** (Arabic), self-hosted with licence files.
- Icons: **Lucide**.
- Themes: light theme first; token structure ready for dark mode.
- Languages: French default, English, full Arabic RTL (mirrored layout, logical properties).
- Accessibility: WCAG 2.2 AA (focus visible, keyboard operation, target sizes, non-colour status cues).
- Responsive: desktop 1440, tablet 768, mobile 390; lists become cards on mobile.

## Representative screens for approval (end of M1)
1. Login
2. Application shell and navigation
3. Company switcher
4. Customer list
5. Customer creation drawer
6. Customer details
7. Arabic RTL interface (same flows)
8. Mobile interface (same flows)
Delivered as the working application plus Playwright screenshots at the three widths and three languages.

## Process
The `frontend-ui` subagent leads, using the Frontend Design plugin and the UI/UX Pro Max skill; `code-reviewer` and `qa` review; accessibility checked with axe in Playwright.
