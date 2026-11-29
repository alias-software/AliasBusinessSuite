# M1 · T07a — Web foundation: handover

- Agent: `frontend-ui` (resumed 2026-11-29 after the 2026-11-28 usage pause) · Branch `m1/07a-web-foundation` (worktree `.claude/worktrees/m1-07a`, base `9da28ea`) · not pushed
- Brief: [T07a-web-foundation.md](T07a-web-foundation.md) · Reviews pending: `code-reviewer`, `qa` (accessibility), `security-reviewer` (light)
- Code verified by CI: `1c6c43f` (this handover is a docs-only commit on top)

## 1. WIP triage (24 uncommitted files left by the paused session)

| Item | Decision | Why |
|---|---|---|
| i18n refactor (`index.ts` → `locale.ts`, `createI18n`, `I18nProvider`, `context`, `format`, `resources`, `locales/{fr,en,ar}/common.json`, `vitest.config.ts`, tests, tsconfig changes) | **kept** unchanged (commit `fe868d6`) | reviewed line by line; 15 tests passed before any change; matches ADR-0009 (fr default + fallback, `<html lang dir>`, fr-MA/en/ar-MA, MAD, Latin digits in Arabic by default) |
| `pnpm-workspace.yaml` catalog + `pnpm-lock.yaml` + package.json changes | **kept**, one entry **removed**: `@radix-ui/react-select` | every other package is on the DEPENDENCIES.md §3 list (or its required peer/plugin), exact versions, published ≤ 2026-11-14, `pnpm install --frozen-lockfile` passes; Select is a styled native `<select>` instead (better keyboard/mobile/RTL, one dependency fewer) |
| `web/packages/eslint-plugin/` (only a `package.json`) | **completed** | the brief requires an RTL lint rule; implemented as an in-repo plugin (no new dependency) |
| `web/packages/ui/fonts/` (Inter variable, IBM Plex Sans Arabic ×4, licences) | **kept** after verification | byte-identical (SHA-256) to the upstream releases, licence files identical to upstream — see §4 |
| `web/packages/ui/src/styles/` (tokens, theme, fonts, base) | **kept**, verified | contrast of every semantic pair checked by a new test; the theme removes the default palette |
| `web/packages/ui/package.json` exports `./brand/*` | **kept** | brand slot lives in `web/packages/ui/brand/` |

Nothing out of scope was found in the WIP; nothing was discarded except the Select dependency.

## 2. Acceptance (brief scope items)

| # | Item | Status | Evidence |
|---|---|---|---|
| 1 | Tailwind v4 in ui + crm; 3-layer tokens (DRAFT) as CSS variables consumed by the theme; sky accent, accessible action colours, neutral surfaces, dark-ready | **done** | `web/packages/ui/src/styles/{tokens,theme,base}.css`; `web/apps/crm/src/index.css` + `vite.config.ts` (`@tailwindcss/vite`); `src/styles/tokens.test.ts` (25 contrast assertions, DRAFT marker, palette removed, focus ring); CRM `vite build` emits 26 kB CSS with the token utilities |
| 2 | Self-hosted Inter + IBM Plex Sans Arabic WOFF2 with OFL licences; no CDN; Lucide | **done** | `web/packages/ui/fonts/**`, `src/styles/fonts.css`; build output contains the 5 WOFF2 files under `/assets/`, no external URL; `lucide-react` icons throughout |
| 3 | Replaceable logo slot, text wordmark "ALIAS" | **done** | `web/packages/ui/brand/Logo.tsx`; AppShell test asserts the wordmark and absence of "ALIAS Informatique" |
| 4 | react-i18next, namespaces, fr (default + fallback)/en/ar, `<html lang dir>`, Intl helpers (dates, numbers, MAD, Latin digits in Arabic); **i18n completeness gate** | **done** (gate wiring: see deviation D1) | `web/packages/i18n/src/*` (tests: `locale`, `format`, `I18nProvider`, `completeness`); namespaces `common`, `ui`, `crm`; gate `web/packages/i18n/scripts/i18n-completeness.mjs` (missing locale/namespace/key, empty value, interpolation mismatch vs French, plural categories per `Intl.PluralRules`), run by the `@alias/i18n` lint script → **web lint** gate, and `pnpm i18n:check` |
| 5 | RTL safety lint: fail on physical-direction classes; directional icons mirror | **done** | `web/packages/eslint-plugin/src/rules/logical-properties.js` (ml/mr/pl/pr/scroll-m*/left/right/text-left/right/float/clear/border-l/r/rounded-l/r/tl/tr/bl/br/origin/bg position, physical arbitrary properties, physical inline styles); wired in `eslint.config.js` for `web/apps/*/src`, `web/packages/ui/{src,brand}`, `web/packages/i18n/src`; also `alias/design-tokens` (no palette / hard-coded colours or lengths) and `alias/no-literal-ui-text` (no untranslated JSX text); 73 RuleTester/unit tests; Pagination chevrons `rtl:-scale-x-100` (test) |
| 6 | Components (Radix where useful, in-repo, accessible) | **done** | `web/packages/ui/src/components/`: Button, IconButton, Input, Field (label/hint/error message keys), Select (native), Checkbox, Dialog, Drawer (logical side), Toast, Skeleton + LoadingState, EmptyState, ErrorState (retry + reference), PermissionDenied, OfflineBanner (+ `useOnlineStatus`), DataTable (TanStack Table v9; table ≥ 768 px, cards below), Pagination, AppShell (skip link, header, nav column ≥ 1024 px, drawer below), LanguageSwitcher, CompanySwitcher (props only). Sample data only in tests |
| 7 | Tests: Vitest + Testing Library + axe per component (render, keyboard, focus, RTL, i18n keys, no serious/critical axe) | **done** with the limits in §6 | `controls.test.tsx`, `overlays.test.tsx`, `states.test.tsx`, `data.test.tsx`, `AppShell.test.tsx`, `src/test/axe.test.tsx` (self-test proves the helper fails on a real violation); `renderWithI18n` throws on any key missing in all locales; CRM `App.test.tsx` (fr default, keyboard switch to Arabic RTL, axe) |
| 8 | Docs: DEPENDENCIES.md T07a rows, TOKENS.md, handover | **done** | `docs/DEPENDENCIES.md` §7.6, `docs/design/TOKENS.md`, this file |

AT-M1-12 / AT-M1-13 groundwork: fr/en/ar + RTL + keyboard + axe at component level, and the loading / empty / error / permission-denied / offline components. The three-width screenshots and browser-level axe are Playwright work (T07b–T09, out of scope here).

## 3. Commits

`edc850c` build(web): catalog · `fe868d6` feat(i18n): provider + Intl · `74120f6` feat(lint): ALIAS ESLint rules · `0961182` feat(i18n): completeness gate · `64b0861` feat(ui): tokens, theme, fonts · `e7e71c4` feat(ui): components, brand, ui translations · `246a674` feat(crm): Tailwind + design system + i18n · `1c6c43f` docs(t07a): dependencies, tokens · this handover.

## 4. Dependencies and licences

All recorded with exact versions, publication dates and licences in [DEPENDENCIES.md §7.6](../../DEPENDENCIES.md). Summary: tailwindcss/@tailwindcss/vite 4.3.5, Radix dialog 1.3.1 / dropdown-menu 2.2.1 / checkbox 1.4.1 / toast 1.3.1 / slot 1.5.0, @tanstack/react-table 9.3.1, i18next 27.1.1, react-i18next 18.0.1, clsx 2.1.1, tailwind-merge 3.7.0 — MIT; lucide-react 1.73.0 — ISC (published 2026-11-14 06:15 UTC, on the brief's cut-off day); dev only: @testing-library/react 16.3.3, /dom 10.4.2, /user-event 14.6.10, jsdom 29.1.1 — MIT; axe-core 4.14.0 — MPL-2.0 (dev-only, allowed by REVIEW-GATES §1). All are on the DEPENDENCIES.md §3 proposal list or are its required peer/plugin (`@testing-library/dom` peer, `@testing-library/user-event` part of Testing Library named in the brief, `@tailwindcss/vite` the Tailwind v4 Vite plugin). No paid dependency. Lockfile: 207 → 331 package entries.

Fonts: Inter 4.1 (variable WOFF2, SHA-256 `693b77d4…a8e3`, identical to `inter-ui` 4.1.1 / rsms/inter v4.1) and IBM Plex Sans Arabic 1.1.0 (4 WOFF2 weights, identical to `@ibm/plex-sans-arabic` 1.1.0), both SIL OFL-1.1, licence files shipped next to the fonts (Plex's Reserved Font Name only binds modified versions; the files are unmodified).

## 5. Actual CI results

Run 2026-11-29 by `frontend-ui`, Windows 11, Docker Desktop running; Node 24.14.0, pnpm 12.8.1, .NET SDK 10.0.401.

**Superseded 2026-11-29 ~13:55 UTC (lead, after owner decision D-23, commit a51f3aa, run from a fresh full clone): `bash scripts/ci.sh` PASS 19/19 (exit 0) and `pwsh -NoProfile -File scripts/ci.ps1` PASS 19/19 (exit 0); `trivy licences` PASS; web tests 176/0 (api-client 5, eslint-plugin 73, i18n 21, ui 74, crm 3); .NET tests 17/0.** Earlier result: 18 of 19 gates PASS in both scripts; `trivy licences` FAILED on two transitive, dev-only packages licensed **MIT-0**, which is not on the `trivy.yaml` allow-list (see §6 D3 — needs owner/lead approval; not changed by this agent).

| Run | Where | HEAD | Result |
|---|---|---|---|
| `bash scripts/ci.sh` | worktree `.claude/worktrees/m1-07a` | `1c6c43f` | 15 PASS (toolchain … web build, semgrep ×3); **gitleaks, trivy vulnerabilities, trivy licences, sbom FAIL** — environmental: the scripts cannot mount a git worktree (§6 D2) |
| `bash scripts/ci.sh` | fresh clone of the branch (scratchpad, not a worktree) | `1c6c43f` | **18 PASS / 1 FAIL** (`trivy licences`) — `CI RESULT: FAIL (1 of 19 gates not passed)` |
| `pwsh -NoProfile -File scripts/ci.ps1` | same fresh clone | `1c6c43f` | **18 PASS / 1 FAIL** (`trivy licences`) — `CI RESULT: FAIL (1 of 19 gates not passed)` |

Gate table (both scripts, fresh clone): toolchain versions PASS · exception expiry PASS · dotnet restore --locked-mode PASS · dotnet format PASS · dotnet build -c Release PASS · dotnet test -c Release PASS · pnpm install --frozen-lockfile PASS · web format:check PASS · web lint PASS (includes `i18n completeness: PASS (3 bundle(s), locales fr, en, ar)`) · web typecheck PASS · web test PASS · web build PASS · gitleaks (history + working tree) PASS · semgrep rule tests PASS · semgrep scan (registry packs) PASS · semgrep scan (ALIAS rules, nosem off) PASS · trivy vulnerabilities (HIGH,CRITICAL) PASS · **trivy licences FAIL** · sbom (CycloneDX) PASS.

Test totals: web **176 passed / 0 failed** (api-client 5, eslint-plugin 73, i18n 21, ui 74, crm 3); .NET 17 passed / 0 failed (unchanged by this task). Trivy vulnerabilities: only the known MEDIUM `minimatch` CVE-2026-118764 (EX-03), no HIGH/CRITICAL.

Trivy licence finding (verbatim): `pnpm-lock.yaml (license) Total: 2 (UNKNOWN: 2)` — `@csstools/color-helpers` 6.1.2 and `@csstools/css-syntax-patches-for-csstree` 1.1.16, licence `MIT-0`, classification `unknown`. Chain: `jsdom` 29.1.1 → `@asamuzakjp/css-color` 5.1.11 → `@csstools/css-color-parser` 4.2.7 → `@csstools/color-helpers` (dev/test only; nothing ships).

## 6. Deviations and limitations

- **D1 — i18n gate is not a separate named gate.** The brief asks to add "i18n completeness" to `scripts/ci.sh`, `scripts/ci.ps1` and the workflow; the lead's instruction for this session forbids editing `scripts/ci.*`. The check therefore runs inside the existing **web lint** gate (`@alias/i18n` lint script: `eslint … && node scripts/i18n-completeness.mjs`), so CI fails on a missing key today. Follow-up (devops, one line per script): add a named gate `i18n completeness` → `pnpm i18n:check`.
- **D2 — CI scripts cannot run gitleaks/Trivy from a git worktree.** In `.claude/worktrees/m1-07a`, `.git` is a file (`gitdir: D:/…/.git/worktrees/m1-07a`): gitleaks fails (`fatal: not a git repository: /src/D:/…`) and Trivy's `--mount type=tmpfs,destination=/src/.git` fails (`not a directory`), so the SBOM gate fails too. Verification was therefore run from a fresh, non-worktree clone of the branch at the same commit (see §5). Follow-up (devops): make the scripts worktree-aware, or document that CI runs from a full clone.
- **D3 — licence policy: MIT-0 — APPROVED by the owner (D-23, 2026-11-29), applied in a51f3aa.** jsdom (approved in DEPENDENCIES.md §3, required for component tests) pulls two `@csstools/*` packages under MIT-0 (MIT No Attribution, OSI-approved, more permissive than MIT). `trivy.yaml` and REVIEW-GATES §1 do not list it, so the licence gate fails. This agent did **not** change the licence policy. Proposed fix for owner/lead approval: add `MIT-0` to the `unencumbered` list in `trivy.yaml` (next to CC0-1.0, Unlicense, 0BSD) and to the REVIEW-GATES §1 allow-list. Alternative: a different DOM test environment (would need its own approval).
- Select uses a native `<select>` (dependency removed) rather than Radix Select.
- jsdom limits: colour contrast is verified from the tokens (test), not rendered pixels; the focus ring is verified as the single global `:focus-visible` rule plus "components do not suppress outlines", not visually; layout at 1440/768/390 and RTL mirroring are verified through the logical/responsive classes, not rendered layout. Real visual, screenshot and browser-axe checks come with Playwright (T07b–T09).
- The frontend-design and UI/UX Pro Max skills named in the brief were not available as tools in this session; visual polish is unreviewed and the tokens remain DRAFT.
- Locale choice lasts for the session (no persistence yet; user preference storage comes with the user profile/API — never tokens in storage).
- CompanySwitcher is a view component; the data and the switch request (antiforgery) arrive with the API client in T07b.

## 7. Follow-ups / next step

1. **Owner/lead decision D3 (MIT-0)** — required for `trivy licences` to pass; then re-run both CI scripts from a full clone.
2. Lead: review (code-reviewer, qa accessibility, security-reviewer light) and the CI follow-ups D1 and D2.
3. T07b: Playwright screenshots at 1440/768/390 × fr/en/ar, browser axe, keyboard flows; API client with antiforgery; login and company switcher wiring.
4. Owner: approve or replace the DRAFT tokens (accent/action hues) and supply the logo at the end-of-M1 screen review.
