# M1 · T07a — Web foundation: design tokens, i18n/RTL, UI components (pulled forward, parallel to T02)

- Owner agent: `frontend-ui` · Reviewers: `code-reviewer`, `qa` (accessibility), `security-reviewer` (light)
- Branch: `m1/07a-web-foundation` (separate worktree, from `main` @ 1cd28dd) · Started 2026-11-28
- Sources: ADR-0009, docs/design/DESIGN-BRIEF.md (D-14), docs/UI-UX.md, ADR-0005 (cookie auth, no tokens in JS), M1 milestone day 7–8
- Acceptance links: groundwork for **AT-M1-12** (fr/en/ar, RTL, 3 widths, keyboard, axe) and **AT-M1-13** (loading/empty/error/permission-denied/offline states). Screens that call the API (login, company switcher data, accounts) come in T07b/T08 once the API contract exists.

## Scope (in)
1. **Tailwind CSS v4** in `web/packages/ui` and `web/apps/crm`; **design tokens** (three layers: primitive → semantic → component) as CSS variables consumed by the Tailwind theme; sky-blue brand accent with accessible action colours; neutral surfaces; light theme with dark-ready token structure. Tokens are **DRAFT** until the owner approves the end-of-M1 screens — mark them so.
2. **Fonts self-hosted** in `web/packages/ui`: Inter (Latin) and IBM Plex Sans Arabic (Arabic), WOFF2, with their OFL licence files; no external font CDN. **Lucide** icons (`lucide-react`).
3. **Brand asset**: replaceable logo slot in `web/packages/ui/brand/` (text wordmark "ALIAS" until the owner supplies a logo; never "ALIAS Informatique").
4. **i18n** in `web/packages/i18n`: react-i18next, namespaces, locales `fr` (default + fallback), `en`, `ar`; `<html lang dir>` follows the locale; `Intl` formatting helpers (dates, numbers, MAD currency; Latin digits in Arabic by default). A script + CI gate **"i18n completeness"** that fails on any key missing in fr/en/ar (add to both `scripts/ci.sh` and `scripts/ci.ps1` and the workflow — you own CI-script changes in this task).
5. **RTL safety**: an ESLint rule (or custom lint script) that fails on physical-direction Tailwind classes (`ml-`, `mr-`, `pl-`, `pr-`, `left-`, `right-`, `text-left`, `text-right`, `border-l`, `border-r`, `rounded-l`, `rounded-r` …) in app and ui code — logical utilities only (`ms-`, `me-`, `ps-`, `pe-`, `start-`, `end-` …); directional icons mirror in RTL.
6. **UI components** (Radix primitives where useful, shadcn/ui pattern, code owned in-repo, accessible): Button, IconButton, Input, Field (label, hint, error with message keys), Select, Checkbox, Dialog, Drawer (side sheet, RTL-aware), Toast, Skeleton, EmptyState, ErrorState (with retry), PermissionDenied, OfflineBanner, DataTable (TanStack Table; desktop table → mobile cards), Pagination, AppShell (header, navigation, content; responsive 1440/768/390), LanguageSwitcher (fr/en/ar), and a props-driven CompanySwitcher view component (data wiring later). No fake data in production code — sample data only in tests.
7. **Tests**: Vitest + Testing Library + `vitest-axe` (or `@axe-core/react`) per component: rendering, keyboard operation, focus visibility, RTL rendering, i18n keys present, axe no serious/critical violations. Use the frontend-design skill and the UI/UX Pro Max skill for visual quality.
8. Docs: `docs/DEPENDENCIES.md` rows under a "T07a" subsection (exact versions, licences — fonts OFL-1.1, lucide ISC); `docs/design/TOKENS.md` (draft token table); task handover in `docs/milestones/M1-tasks/T07a-handover.md`.

## Rules
- Versions exact, **published on or before 2026-11-14**; pnpm catalog + `minimumReleaseAge` respected; licences recorded.
- Do not edit `src/**`, `tests/**` (.NET), migrations, `Directory.*.props`, `.claude/**` (parallel task T02 owns the .NET side).
- No calls to real APIs; no tokens in localStorage; antiforgery handling comes with the API client in T07b.
- Commit on `m1/07a-web-foundation` in small conventional commits ending with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`; do not push.
- Done = `bash scripts/ci.sh` and `pwsh scripts/ci.ps1` both PASS (all gates incl. the new i18n gate).

## Out of scope
Login and company switcher wired to the API, accounts screens, Playwright end-to-end tests (T07b–T09).
