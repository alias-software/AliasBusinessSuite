# ADR-0009: Internationalisation, RTL and design system foundation

- Status: **Accepted** (2026-11-25, product owner — Control Room D-01)
- Date: 2026-11-25
- Amendment note, 2026-12-29: the proposed sky-blue accent with neutral surfaces was replaced by the Médina design (D-26). See [docs/design/TOKENS.md](../design/TOKENS.md).

## Context
French default, English and Arabic RTL; local dates, numbers and MAD currency; WCAG 2.2 AA; reusable tokens/components; approve representative screens before scaling (UI-UX.md).

## Decision
- **i18n**: react-i18next with namespaced JSON resources per package/app, locales `fr` (default + fallback), `en`, `ar`. CI check fails on missing keys in any locale. Server returns message keys, not prose.
- **Formatting**: `Intl.DateTimeFormat`/`NumberFormat` with locale `fr-MA`, `en`, `ar-MA`; currency MAD by default; Latin digits in Arabic UI by default (open question — confirm with pilots).
- **RTL**: `<html dir>` follows locale; components use Tailwind logical utilities (`ms-*`, `pe-*`, `start-*`) only — a lint rule forbids physical `ml-/mr-/left-/right-` classes in app code; directional icons mirror.
- **Fonts** (D-14): self-hosted (no external CDN, works on-prem): **Inter** for Latin text and **IBM Plex Sans Arabic** for Arabic, both SIL OFL-1.1 (license files shipped with the fonts, verified when added). Icons: **Lucide** (ISC).
- **Brand** (D-14): name "ALIAS" only (never "ALIAS Informatique"); modern, premium, professional enterprise look; logo is a replaceable shared brand asset in `web/packages/ui/brand/`. Design brief: [docs/design/DESIGN-BRIEF.md](../design/DESIGN-BRIEF.md).
- **Tokens**: three layers (primitive → semantic → component) as CSS variables consumed by the Tailwind theme; proposed sky-blue accent, neutral surfaces; light theme first, dark theme later. Tokens are **draft** until approved at end of M1.
- **Components**: Radix-based primitives in `web/packages/ui` (shadcn/ui pattern, code owned in-repo): Button, Input, Field, Select, Dialog/Drawer, DataTable (TanStack Table), Toast, EmptyState, ErrorState, PermissionDenied, Skeleton, AppShell with navigation and company switcher.
- **Responsive**: 1440 / 768 / 390 px reference widths; lists become cards on mobile.

## Verification
AT-M1-12/13: Playwright at three widths × three locales, axe zero serious/critical, keyboard-only flow; missing-translation check in CI.
