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
| 8 | Docs: DEPENDENCIES.md T07a rows, TOKENS.md, handover | **done** | `docs/DEPENDENCIES.md` §7.7, `docs/design/TOKENS.md`, this file |

AT-M1-12 / AT-M1-13 groundwork: fr/en/ar + RTL + keyboard + axe at component level, and the loading / empty / error / permission-denied / offline components. The three-width screenshots and browser-level axe are Playwright work (T07b–T09, out of scope here).

## 3. Commits

`edc850c` build(web): catalog · `fe868d6` feat(i18n): provider + Intl · `74120f6` feat(lint): ALIAS ESLint rules · `0961182` feat(i18n): completeness gate · `64b0861` feat(ui): tokens, theme, fonts · `e7e71c4` feat(ui): components, brand, ui translations · `246a674` feat(crm): Tailwind + design system + i18n · `1c6c43f` docs(t07a): dependencies, tokens · this handover.

## 4. Dependencies and licences

All recorded with exact versions, publication dates and licences in [DEPENDENCIES.md §7.7](../../DEPENDENCIES.md). Summary: tailwindcss/@tailwindcss/vite 4.3.5, Radix dialog 1.3.1 / dropdown-menu 2.2.1 / checkbox 1.4.1 / toast 1.3.1 / slot 1.5.0, @tanstack/react-table 9.3.1, i18next 27.1.1, react-i18next 18.0.1, clsx 2.1.1, tailwind-merge 3.7.0 — MIT; lucide-react 1.73.0 — ISC (published 2026-11-14 06:15 UTC, on the brief's cut-off day); dev only: @testing-library/react 16.3.3, /dom 10.4.2, /user-event 14.6.10, jsdom 29.1.1 — MIT; axe-core 4.14.0 — MPL-2.0 (dev-only, allowed by REVIEW-GATES §1). All are on the DEPENDENCIES.md §3 proposal list or are its required peer/plugin (`@testing-library/dom` peer, `@testing-library/user-event` part of Testing Library named in the brief, `@tailwindcss/vite` the Tailwind v4 Vite plugin). No paid dependency. Lockfile: 207 → 331 package entries.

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

## 8. Review round 1 (2026-11-29)

Reviews: code-reviewer APPROVE WITH NITS; security no Critical/High/Medium; qa no Critical/High, 5 Medium. Fixes on `m1/07a-web-foundation` after the lead's `a51f3aa` (MIT-0, owner D-23) and `5aefaf1`: `a548ce9`, `7cb214e`, `eeb2989`, `ad7818b`, `30f48ef` (+ this handover commit).

| Finding | Fix | Proof (test) |
|---|---|---|
| QA F1 loading Button lost focus | `aria-disabled` + activation/submit ignored, stays focusable; persistent polite status next to the button announces the loading text | `review.test.tsx` "F1 — stays the active element…"; `controls.test.tsx` loading test |
| QA F2 Pagination ends dropped focus | prev/next use `aria-disabled`, activation ignored | `review.test.tsx` "F2" (controlled wrapper to the last page; focus stays on Next inside the nav); `data.test.tsx` |
| QA F3 live regions inserted with text / aria-busy around status | `AnnouncerProvider` (in AppShell) = one persistent polite region; LoadingState announces through it and clears on unmount; EmptyState no longer `role=status` (opt-in `announce`); DataTable and CompanySwitcher keep a persistent status outside `aria-busy` | `review.test.tsx` "F3" (same element before/after, text changes); `overlays.test.tsx` CompanySwitcher; `data.test.tsx` loading |
| QA F4 table scroller not keyboard reachable | `role=region`, `aria-label`=caption, `tabIndex=0`, global focus ring | `review.test.tsx` "F4" |
| QA F5 sticky header / toast viewport | `scroll-padding-block-start: calc(header-height + --alias-scroll-padding-gap)`; empty toast viewport `pointer-events-none`, toasts `pointer-events-auto` | `tokens.test.ts`; `review.test.tsx` toasts |
| QA F6 weak tests | Drawer keyboard open + Tab cycle + focus return; Radix toast live region polite / assertive (danger) contains the title; Checkbox describedby target texts; CRM keyboard-only language switch; reduced-motion assertion; axe in `ar` for controls, states+data, overlays+shell | `review.test.tsx`, `tokens.test.ts`, `web/apps/crm/src/App.test.tsx` |
| QA F7 / F8 | danger toasts `duration=Infinity` (documented: field errors stay inline in Field); `swipeDirection` left in RTL; toast region name now translated (it was Radix's English default) | `review.test.tsx` (fake timers: info closes, danger stays; `data-swipe-direction=left`; Arabic region name) |
| QA F9 Checkbox | 24 px root around a 20 px box; description + error + external `aria-describedby` merged; optional `error` (FieldError) with `aria-invalid` | `review.test.tsx` "F9" |
| QA F10 / code M-1 | class rules follow same-file `const` initialisers (incl. `as const`, member access, nested `cn()`); `translate-x-*` and horizontal gradients need an `ltr:`/`rtl:` pair; imported constants not followed (documented in `class-contexts.js`) | `eslint-plugin/src/review.test.js` |
| QA F11 | `title` with the full text on truncated company and navigation names | `review.test.tsx` |
| QA F12 | OfflineBanner inside the `<header>` (banner landmark) | `review.test.tsx` |
| QA F13 | Inter `font-feature-settings` only for `html:not(:lang(ar))`; skip-link target `main` without ring; drawer dialog named "Menu" (nav landmark keeps "Navigation principale") | `tokens.test.ts`, `review.test.tsx`, `AppShell.test.tsx` |
| Code M-2 / L-5 | date defaults merged (only `digits`/`timeZone` keeps `dateStyle`); `YYYY-MM-DD` formatted in UTC | `i18n/src/format.test.ts` |
| Code L-1 | `_` read as a space in arbitrary values; 2rem overlay gap → `--alias-overlay-viewport-gap` | `review.test.js`; lint passes on Dialog/menu |
| Code L-2 | literal JSX expression children, template literals without expressions, conditional/logical literals, component text props (`title`, `description`, `hint`, `caption`, `header`, …) | `review.test.js` |
| Code L-4 | `ESLint.calculateConfigForFile` asserts the three rules are `error` in crm, ui/src, ui/brand, i18n/src and only literal-text is off in tests | `review.test.js` |
| Code N-3 | unused keys removed (`common:locale.current`, `ui:actions.close`, `ui:shell.closeNavigation`); `ui:shell.menu`, `ui:toast.label` added | i18n completeness PASS |
| Security S1 | REVIEW-GATES §1: MIT-0 allowed test-only (D-23); shipped MIT-0 needs its own row + approval; `trivy.yaml` unchanged | docs |
| Security S3 | five full SHA-256 + tarball URL, integrity and path in DEPENDENCIES §7.7; `fonts/SHA256SUMS` | `ui/src/styles/fonts.test.ts` |
| Security S4 | UI-UX.md: `t()` output only into React children/attributes, never HTML sinks; no markup in translations without review | docs |
| Security S7 / N-2 | DEPENDENCIES header: cut-offs T01 ≤ 2026-11-13, T07a ≤ 2026-11-14 | docs |

Code nits N-1, N-4–N-7, N-9 (texts received after round 1; fixed on the rebased branch, base `ec1ccdf`):

| Nit | Fix | Proof |
|---|---|---|
| N-1 theme.css named `alias/no-hardcoded-colors` | comment now names `alias/design-tokens` | `web/packages/ui/src/styles/theme.css` |
| N-4 CRM "keyboard" test used `user.click` | verified: since round 1 (F6) the test is keyboard-only — Tab ×3, Enter, ArrowDown ×2, Enter; no `user.click` in `web/apps/crm/src/App.test.tsx` | CRM test "switches to Arabic right-to-left with the keyboard only" |
| N-5 Button `asChild` silently ignored `icon`/`loading` | props are a discriminated union: with `asChild: true`, `icon`, `loading`, `loadingLabel` are `never` (type error), documented in the JSDoc | `review.test.tsx` "N-5" (renders only the child; two `@ts-expect-error` checked by `pnpm typecheck`) |
| N-6 indeterminate dash only when controlled | both icons rendered; visibility follows the Radix root `data-state` (`group-data-[state=indeterminate]`) | `review.test.tsx` "N-6" (`defaultChecked="indeterminate"` → `aria-checked=mixed`, dash class driven by data-state) |
| N-7 comparison operands linted as classes | `collectStrings` skips `BinaryExpression` comparison operands (`===`, `!==`, `<`, `in`, …) | `eslint-plugin/src/review.test.js` (valid `cn(v === "text-left" && "ps-2")`; invalid `cn(v === "x" && "pl-2")` still reports `pl-2`) |
| N-9 completeness script not type-checked | `// @ts-check`, `allowJs`/`checkJs` with `scripts` in the i18n tsconfig, JSDoc types; `.d.mts` removed (no drift); `scripts/node-shim.d.ts` types the Node APIs; non-object namespace files reported | `pnpm typecheck`; `completeness.test.ts` new case |

Also found and fixed while resuming: the `AnnouncerProvider`/`useAnnounce` exports of `@alias/ui` had been left uncommitted and an empty `src/components/index-exports.tmp` had been committed by mistake in the round-1 fix commit (`1e7efa1`).

Results in the worktree at `30f48ef` (run by `frontend-ui`): `pnpm lint` exit 0 (includes `i18n completeness: PASS (3 bundle(s), locales fr, en, ar)`), `pnpm typecheck` exit 0, `pnpm test` exit 0 — **243 passed / 0 failed** (api-client 5, i18n 24, eslint-plugin 110, ui 101, crm 3); `pnpm run format:check` PASS; `pnpm build` PASS; `pnpm install --frozen-lockfile` PASS (no dependency change in this round). Lead CI on the rebased `ec1ccdf` from the full clone: `ci.sh` and `ci.ps1` 19/19 PASS, web 243/0, .NET 128/0 (reported by the lead).

Results after the nits, worktree at `56e4fe4` (run by `frontend-ui`, 2026-11-30): `pnpm lint` exit 0 (`i18n completeness: PASS (3 bundle(s), locales fr, en, ar)`), `pnpm typecheck` exit 0, `pnpm test` exit 0 — **248 passed / 0 failed** (api-client 5, eslint-plugin 112, i18n 25, ui 103, crm 3), `pnpm run format:check` exit 0. CI scripts not re-run by this agent.

Follow-ups recorded (not implemented): **S2** CSP vs `react-style-singleton` (Radix scroll lock injects a `<style>`; applies to every Radix overlay, including the Médina `UserMenu` added in §10): in T07b/T09 provide a nonce via `get-nonce` or accept a degraded scroll lock — never `'unsafe-inline'`. **S5** navigation `href`s are app-defined only (never from API data without validation). **S6** T07b: server-side membership check on company switch; map problem details to message keys. **L-3 / D1** named i18n gate (devops). **D2** CI from a worktree (devops). **Playwright-only (T07b–T09)**: layout at 1440/768/390, rendered contrast and focus ring, zoom/reflow (400 %), target sizes in the browser, screen-reader announcements, Arabic font rendering. **N-8, N-10** as listed by the reviewer.

## 9. Review round 2 fixes (2026-12-02)

Round 2: code-reviewer APPROVE WITH NITS; security and qa 0 Critical/High/Medium. Final fix list applied by `frontend-ui` on `m1/07a-web-foundation` (base `7b7460b`), test-first where behaviour changed (each new test failed before its fix, except the two "control" cases noted below).

| Item | Fix | Commit | Proof (test) |
|---|---|---|---|
| R2-3 lint flagged `translate-x-0` | `translate-x-0` (also `-translate-x-0`) is direction-neutral; `translate-x-0.5`/`-px`/`-full` still need an `ltr:`/`rtl:` pair | `c7b8285` | `eslint-plugin/src/review.test.js` (`unpairedDirectional` allows `translate-x-0`, flags `0.5`/`px`; RuleTester valid case) |
| R2-1 LoadingState unmount wiped another view's message | `announce()` returns a clear function that does nothing once another message was announced; LoadingState uses it as its effect cleanup (`Announce` type now returns `() => void`) | `74c9701` | `review2.test.tsx` "R2-1" (two LoadingStates, the first unmounts, the second's message remains; owner unmount still clears — control case, passed before) |
| R2-5 useless `useMemo` in Announcer | removed; the `useCallback` value is passed directly | `74c9701` | typecheck/lint |
| N1 announcer inside aria-hidden app root | region portalled to `document.body` (outside the app root); round-1 tests now query `document` | `93dd514` | `review2.test.tsx` "N1" (LoadingState in an open Drawer: app root is `aria-hidden`, region is a body child with no `aria-hidden` ancestor and receives the text; region removed with the provider — control case) |
| N2 DataTable first load not announced | with an `AnnouncerProvider` the table announces through it (no second status region); otherwise its own region mounts empty and receives the text in an effect after mount | `8658d81` | `review2.test.tsx` "N2" (server markup of a loading table has an empty status; text after mount; provider path announces and clears) |
| N3 offline banner taller than the header token (WCAG 2.4.11) | new token `--alias-shell-header-offset` (default `var(--alias-shell-header-height)`); AppShell measures the header (ResizeObserver) and sets it on `<html>`, removes it on unmount; `scroll-padding-block-start` and the desktop nav `top`/height use it; TOKENS.md updated; test setup's ResizeObserver stub made replaceable | `b5a72a7` | `review2.test.tsx` "N3" (recording ResizeObserver double; 105 px published, cleared on unmount, nothing published at height 0); `tokens.test.ts` |
| N7 hover on aria-disabled buttons | every variant keeps its resting background on `hover`/`active` when `disabled` or `aria-disabled` (built CSS: `.aria-disabled\:hover\:bg-action[aria-disabled=true]:hover`, outranks `:hover`) | `1220bc3` | `review2.test.tsx` "N7" (4 variants) |
| R2-2 asChild ignored aria-disabled | capture-phase guard on the Slot: `preventDefault` + `stopPropagation` when `aria-disabled`, so the child's own `onClick`, the Button `onClick` and link navigation do not run; child stays focusable; JSDoc updated | `146eee4` | `review2.test.tsx` "R2-2" (click and Enter on an aria-disabled link: default prevented, no handler called, focus kept; enabled link — control case) |
| N5 F1/F2 tests | `disabled === false` asserted for the loading button and the last-page Next | `caa590c` | `review.test.tsx` F1, F2 |
| N6/R2-4 (optional) table scroller always a tab stop | `role=region`, `aria-label`, `tabIndex=0` only while the scroller overflows (ResizeObserver on scroller + table; assumed scrollable without ResizeObserver); F4 test reduced to structure, keyboard/naming moved to N6 | `c589118` | `review2.test.tsx` "N6/R2-4" (no overflow → no role/tabindex; overflow → named region reached by Tab; back to no overflow) |
| N4/R2-6/I-2 pre-rebase ids in §8 | `05ab4e4`/`a13a3ba`/`023fa6d`/`641a0dc`/`f4baf1d` → `a548ce9`/`7cb214e`/`eeb2989`/`ad7818b`/`30f48ef` | `2c6136e` | docs |
| I-1 DEPENDENCIES header | "(§7.6)" → "(§7.7)" | `2c6136e` | docs |

Nothing skipped. Results in the worktree at `c589118` (code; docs-only commits after it), run by `frontend-ui` from the repository root, 2026-12-02: `pnpm run format:check` exit 0; `pnpm -r lint` exit 0 (`i18n completeness: PASS (3 bundle(s), locales fr, en, ar)`); `pnpm -r typecheck` exit 0; `pnpm -r test` exit 0 — **266 passed / 0 failed** (api-client 5, i18n 25, eslint-plugin 116, ui 117, crm 3; before this round 248: eslint-plugin 112, ui 103); `pnpm -r build` exit 0. No dependency change (`react-dom/server`, used by one test, is part of the existing `react-dom`). CI scripts (`scripts/ci.sh` / `ci.ps1`) not re-run by this agent (worktree limitation D2).

Limits: jsdom has no layout, so N3 (real header height), N6 (real overflow) and N7 (hover colour) are verified with test doubles and the built CSS, not rendered pixels; the Playwright checks of T07b–T09 should cover the offline banner + focused element under the header, the table tab stop at 768/1440 px and the inactive hover. Playwright follow-up (round 3 Nit-3): when a focused table scroller stops overflowing (resize between 768 and 1440 px), it loses `tabIndex`; check where focus goes and that it is not lost to `<body>`.

Round 3 (code review of `7b7460b..0f11427`, APPROVE WITH NITS): L-1 DataTable fallback text set after `announceDelayMs`, never in the insertion frame (`a50b453`, fake-timer test); Nit-2 announcer region carries `lang`/`dir` from the locale and Nit-1 JSDoc "client-only, do not hydrate" (`86cb6fd`, test `ar`→`rtl`, `fr`→`ltr`); Nit-3 Playwright follow-up above. Results at `86cb6fd`: format:check, lint (i18n completeness PASS), typecheck, build exit 0; tests **269 passed / 0 failed** (api-client 5, i18n 25, eslint-plugin 116, ui 120, crm 3).

## 10. Médina restyle (owner decision D-26, 2026-12-05)

Agent `frontend-ui`, branch `m1/07a-web-foundation` (worktree `.claude/worktrees/m1-07a`, base `1d4a17a`), not pushed. A restyle, not a rebuild: every existing component API, a11y/RTL/i18n test and CI gate kept; APIs only gained optional props (`AppShell.productName`, `DataTable.renderCard`). Inputs: the owner's choice of direction **B — Médina** (Control Room D-26, answered 2026-11-30), the approved mockups (copied to [docs/design/medina/](../../design/medina/README.md) without their Google Fonts and canvas-runtime links), the art-direction token notes, and the frontend-design / UI-UX Pro Max skill guidance (read from the plugin files; no Skill tool in this session).

### What changed

| Area | Change | Where |
|---|---|---|
| Tokens | Médina palette (limestone/sand surfaces, ink navy actions and headings, sky on ink only, Médina status chips + `discovery`/`neutral`, monogram tokens), 10/14/16 px radii, arch-foot radius, ink-tinted shadows; ink-band re-mapping `[data-surface="ink"]` and `[data-surface="ink-until-md"]`; compact density block; header 4rem, nav 14.5rem, rows 52 px | `ui/src/styles/tokens.css`, `theme.css`, `base.css` (headings `fg-strong`); [TOKENS.md](../../design/TOKENS.md) |
| Shell | Ink header band with the zellige lattice at the end edge (mirrors), arch brand mark, optional product name (home link name "ALIAS CRM — accueil", label in name), limestone navigation with diamond markers (current: raised sheet + bold + filled diamond), `data-density` | `AppShell.tsx`, `brand/Logo.tsx` |
| New components | `DensityProvider` / `useDensity`, `UserMenu` (display preferences: density), `Amount`, `Badge`, `Monogram` (+ `initialsOf`), `PageHeader` (mobile ink band), `ZelligeLattice` / `ZelligeStrip` | `ui/src/components/*`, exported from `@alias/ui` |
| Restyled | buttons (semibold; primary ink navy; secondary warm white + navy text), menus, CompanySwitcher trigger (bordered, as in the mockup), Drawer (floating sheet ≥ 768 px with zellige top strip), Dialog/State titles, state icons in an arch, DataTable sheet (sand header row, navy headings, warm row dividers, density tokens, `renderCard`) | `ui/src/components/*` |
| Amounts | `formatAmount` (fr/ar `4.862.300,50 MAD`, en `4,862,300.50 MAD` — D-28), `useFormatters().amount` | `i18n/src/format.ts`, `context.ts` |
| CRM | `DensityProvider`, `UserMenu` (preferences, no user before T07b), `PageHeader`, product name; dev-only visual fixture (shell + customer list, synthetic data) at `/fixtures/medina.html` (Vite dev server; not bundled) | `web/apps/crm/src/App.tsx`, `src/fixtures/*`, `fixtures/medina.html` |
| Dependencies | none added; `@alias/crm` declares the existing `lucide-react` catalog entry (lockfile importer entry only) | `docs/DEPENDENCIES.md` §7.7 note |

### Owner decisions implemented

1. **Amount format** (D-26, made locale-specific by **D-28**): ISO code `MAD` after the number in every locale, Latin digits, two decimals only for fractional amounts. fr and ar `4.862.300 MAD` / `4.862.300,50 MAD`; en `4,862,300 MAD` / `4,862,300.50 MAD`. `formatAmount(amount, currency, locale)`; `useFormatters().amount` passes the active locale. `Amount` isolates it with `<bdi dir="ltr">`. Deterministic: Intl `en`/`nu-latn` gives digits and grouping, separators mapped per locale in code; exact strings tested (incl. rounding, negatives, `-0`, invalid input, 13-digit values, half-centimes, centime overflow).
2. **Density**: comfortable by default, compact per user. `DensityProvider` stores `alias.ui.density:<userId>` (or `alias.ui.density` before sign-in) in `localStorage` inside try/catch (falls back to the default for the session); `data-density` on the shell root and `<html>`; components read token variables only. Toggle in the header `UserMenu` ("Densité d'affichage" — Confortable / Compact, with hints), fr/en/ar, keyboard operable. No keyboard shortcuts existed besides the toast F8 hotkey, which is unchanged.

### Accessibility and RTL checks added

- Contrast (token test, now 79 cases): every new text/background pair on light surfaces, the ink band pairs (white, ink-200, sky links, sky focus, sky primary with navy text), the status chips (incl. discovery/neutral), monograms; focus ≥ 3:1 on limestone, sand, sky-100 and navy; input border ≥ 3:1 on surface, limestone and sand-50 (mockup `#9c907b` darkened to `#8c806b`, see TOKENS.md "Deviations"); mobile ink block identical to the header block; density: compact rows/controls/nav items ≥ 24 px and only layer-3 tokens change.
- Behaviour (`ui/src/components/medina.test.tsx`, 25 cases; CRM +4): density default/persistence per user/user switch/invalid value/storage throwing/outside provider; keyboard-only density switch through the user menu (focus returns to the trigger) with axe on the open menu; Arabic preferences menu `dir=rtl` + axe; ink header `data-surface`, lattice `end-0`, label in name; current nav item cues; `Amount` `bdi dir=ltr` in Arabic; Badge icon + text; initials incl. Arabic; PageHeader h1 + axe; `renderCard`; zellige `aria-hidden` + unique sanitised ids + `rtl:-scale-x-100`; drawer strip + axe; CRM: keyboard-only compact switch remembered across a re-render, product name, fixture in fr/ar with axe and isolated Arabic amounts.
- Zellige and arch motifs are symmetric tiles; only the lattice fade direction mirrors (`rtl:-scale-x-100`). Logical properties only (lint passes).

### Results (run by `frontend-ui` in the worktree, 2026-12-05, Node 24.14.0, pnpm 12.8.1)

| Command (repository root) | Result |
|---|---|
| `pnpm run format:check` | exit 0 — "All matched files use Prettier code style!" |
| `pnpm -r lint` | exit 0 — `i18n completeness: PASS (4 bundle(s), locales fr, en, ar)` (the fixture namespace is the 4th bundle) |
| `pnpm -r typecheck` | exit 0 |
| `pnpm -r test` | exit 0 — **347 passed / 0 failed** (before: 269). api-client 5, eslint-plugin 116, i18n 31 (+6), ui 188 (+68: 43 token cases, 25 Médina), crm 7 (+4) |
| `pnpm -r build` | exit 0 — CRM `vite build`: CSS 40.2 kB (8.4 kB gzip), JS 439 kB (141 kB gzip); no fixture code or data in `dist` |
| `pnpm install --frozen-lockfile --offline` | exit 0 ("Lockfile is up to date") |

CI scripts (`scripts/ci.sh` / `ci.ps1`) not re-run by this agent (worktree limitation D2).

### Screenshots, first pass (git-ignored, `artifacts/medina/` in the worktree; superseded by `artifacts/medina-r2/`, see §10.1)

Taken from the Vite dev server (`/fixtures/medina.html` and the real app `/`) with the Playwright-installed Chromium **headless shell** binary (`chrome-headless-shell --screenshot --window-size=W,H`, device scale 1) — the `@playwright/test` package is not installed in the repository, so these are CLI screenshots, not Playwright tests. (The full headless Chrome enforces a minimum window width; its 390 px captures were wrong and were discarded.)

`fr-desktop-1440.png`, `fr-desktop-1440-compact.png`, `en-desktop-1440.png`, `ar-desktop-1440.png`, `fr-tablet-768.png`, `ar-tablet-768.png`, `fr-mobile-390.png`, `ar-mobile-390.png`, `ar-mobile-390-compact.png`, `crm-home-fr-1440.png`, `crm-home-fr-390.png`.

### Limitations

- jsdom has no layout or colour: contrast is proven from tokens, layout and mirroring by classes and the screenshots above; browser axe, focus-ring pixels, 400 % zoom and screen-reader output remain Playwright work (T07b–T09). Open menus, the drawer and hover states were not captured (CLI screenshots cannot interact).
- The fixture uses synthetic data from the mockups and is served only by the dev server; the real accounts list is T08.
- The table scrolls horizontally at 768 px (all seven columns do not fit); at 390 px it becomes cards as designed. (Round-1 review F1: it also overflowed at 1440 px — fixed in §10.1.)

### Decisions still needed from the owner

1. ~~Amount format in English and Arabic~~ — decided by **D-28** (locale separators, `MAD` everywhere); implemented in §10.1.
2. ~~Mobile navigation~~ — decided by **D-28**: T07b adds a bottom tab bar (see §10.1 follow-ups).
3. ~~Header features~~ — decided by **D-28**: T07b/T08 when their APIs exist.
4. Final approval of the Médina tokens at the end-of-M1 screen review (still DRAFT).

### 10.1 Médina review fixes (2026-12-05)

Agent `frontend-ui`, same worktree and branch, not pushed. Commits on top of `dd02800`:

| Commit | Review items | Change |
|---|---|---|
| `363e98c` | D-28, L-2, F6, N-1 | `formatAmount` separators per locale (fr/ar `4.862.300,50 MAD`, en `4,862,300.50 MAD`); `RangeError` when the centime count is not finite (`1e307`, `-Number.MAX_VALUE`); JSDoc: inputs already rounded to the centime; pinned half-centime cases (`0.005` → `0,01`, `1.005` → `1`, `2.675` → `2,68`); I18nProvider test in English |
| `5e26b78` | F4, F5, N-3 | ink-band control border ink-300 `#6a87b4` (3.97 on ink-900, 3.33 on hover ink-800; the mockup's ink-400 was 2.71 on hover); both ink scopes re-map through the semantic ink tokens (N-3: `focus-on-ink`, `ink-raised`, `on-ink-muted`, `ink-border` are now used, none left reserved); new contrast pairs: ink border on ink-raised, focus/accent and `on-ink-muted` on the zellige lattice colours, light `border-input` on `surface-sunken` |
| `660afaf` | F1, F7 | `wide` breakpoint (90rem); `DataTableColumn.hideBelow`; cell padding 0.75rem below 96rem; decorative end-edge fade while the table can still scroll (logical end, RTL-aware `scrollLeft`); `UserMenu` accessible name starts with the visible name (WCAG 2.5.3) |
| `17a2612` | F1, F2, F3 | fixture: ICE hidden below 1440 px (still in the cards), filters stack until `lg` (view tabs no longer clipped), city / rep / date cells `nowrap` |
| `3306d93` | SR-1 | `DensityProvider` / `useDensity` JSDoc: `userId` is an opaque internal id, never an e-mail or login (it ends up in a `localStorage` key) |
| `36cd780` | SR-2, L-1 | fixture kept out of production three ways: `@source not "./fixtures"` in `src/index.css` (fixture has its own `fixture.css`), `scripts/check-dist.mjs` after `vite build` (fails on fixture files or markers in html/js/css/maps), ESLint `no-restricted-imports` of `**/fixtures/**` from app code. Each guard verified negatively (lint error on a test import, check-dist exit 1 on an injected marker) |
| `b3827e3` | SR-3 | fictional ICE numbers `000000000000001`…`008` and "Noria Logistique Nord SARL" in the fixture and the mockup copies (`docs/design/medina/`) |
| `635ea60` | N-6, N-7 | CRM density test focuses the preferences button directly and clears `localStorage` after each test; fixture "no revenue" dash `aria-hidden` with a screen-reader text |
| (this commit) | — | TOKENS.md (D-28, ink border, `wide`, `hideBelow`, fade, new pairs) and this section |

**Results** (frontend-ui, worktree, 2026-12-05, Node 24.14.0, pnpm 12.8.1, on `635ea60` + docs):

| Command (repository root) | Result |
|---|---|
| `pnpm run format:check` | exit 0 — "All matched files use Prettier code style!" |
| `pnpm -r lint` | exit 0 — `i18n completeness: PASS (4 bundle(s), locales fr, en, ar)` |
| `pnpm -r typecheck` | exit 0 |
| `pnpm -r test` | exit 0 — **364 passed / 0 failed** (was 347): api-client 5, eslint-plugin 116, i18n 35 (+4), ui 201 (+13), crm 7 |
| `pnpm -r build` | exit 0 — CSS 42.85 kB (8.58 kB gzip), JS 439.27 kB (141.46 kB gzip); `check-dist: PASS (no fixture code or files in dist)` |
| `pnpm install --frozen-lockfile --offline` | exit 0 ("Already up to date") |

CI scripts (`scripts/ci.sh` / `ci.ps1`) not re-run by this agent (worktree limitation D2).

**Layout measurements** (Chrome headless shell 1x via the DevTools protocol, `Emulation.setDeviceMetricsOverride`, dev server `/fixtures/medina.html`; table scroller `scrollWidth / clientWidth`, document width):

| Width | fr | en | ar |
|---|---|---|---|
| 1440 | 1150 / 1150, fits | 1150 / 1150, fits | 1150 / 1150, fits |
| 1440 compact | 1150 / 1150, fits (fr) | — | — |
| 1280 | 990 / 990, fits | 990 / 990, fits | 990 / 990, fits |
| 768 | 947 / 718, scrolls: named region + end fade | — | 873 / 718, scrolls: region + fade on the left |
| 390 | cards (table hidden) | — | cards |

The document never scrolls horizontally (document width = viewport at every width). Before the fixes: fr 1440 1164 / 1150, en 1440 1158 / 1150, fr 1280 1164 / 990. At 1440 the ICE column is shown; at 1280 and 768 it is hidden (0 px) and stays in the mobile cards. The view tabs fit their group at 768 px and above; at 390 px they are a horizontally scrolling row (641 / 390 fr, 496 / 390 ar), as in the mockup.

**Screenshots** (git-ignored, `artifacts/medina-r2/` in the worktree): `fr-desktop-1440.png`, `en-desktop-1440.png`, `ar-desktop-1440.png`, `fr-desktop-1440-compact.png`, `fr-desktop-1280.png`, `en-desktop-1280.png`, `ar-desktop-1280.png`, `fr-tablet-768.png`, `ar-tablet-768.png`, `fr-mobile-390.png`, `ar-mobile-390.png`, `ar-mobile-390-compact.png`, `crm-home-fr-1440.png`. These are scripted CDP captures, not Playwright tests.

**Re-review round (2026-12-05/06):** security all SR fixed; code APPROVE WITH NITS; QA PASS (F1–F7, D-28 confirmed). Final fixes:

| Commit | Item | Change |
|---|---|---|
| `20a79b3` | QA New-1 (Medium) | fixture filters stack until `xl` (1280 px); in the row the view tabs keep their width (`xl:shrink-0`) and the search shrinks (`xl:min-w-0`) |
| `19c3985` | QA Low 1 | CRM language test: Tab from the language switcher reaches "Préférences d'affichage", Shift+Tab returns |
| `fd5b027` | QA Low 2 | TOKENS.md rule: no control relies on the zellige lattice as background (ink-300 border is 2.72 / 2.44 against lattice lines) |
| `86e4c3d`, `92adfea` | R4-L1 | `check-dist.mjs` fails without a `.js.map` and scans for the fixture-only name "Noria Logistique Nord" ("Sahara Emballages SA" is unusable: it is the JSDoc example in `ui/src/components/initials.ts`). Verified negatively: injected name in JS → exit 1, in CSS → exit 1, maps removed → exit 1; clean build → PASS |
| `9d21ce9` | R4-N1, R4-N2 | **R4-N1**: the fade ends above a classic scrollbar track (`offsetHeight - clientHeight - 1`, 1 px with overlay scrollbars) + test; **R4-N2**: inner scroller no longer repeats `hidden md:block`. (The commit message and the first test labels had N1/N2 swapped; labels corrected in `880113d`, commit message left as is.) |
| `d0c37d6` | R4-N3 | `formatAmount` throws `RangeError` for an unsupported locale (incl. prototype keys such as `toString`) + test |
| `b4853e9` | Security Info | S2 follow-up (§8) names `UserMenu`; this table |
| `4e1cb41` | — | `data.test.tsx` mobile-card test checks the wrapper's `hidden md:block` (moved there by R4-N2; caught by the full test run) |

View-tab measurements after New-1 (group `scrollWidth / clientWidth`, `/fixtures/medina.html`, headless shell via CDP; table scroller in brackets):

| Width | fr | en | ar |
|---|---|---|---|
| 1024 | 617 / 617 (table 947 / 734, scrolls with fade) | 557 / 557 (942 / 734) | 472 / 472 (873 / 734) |
| 1100 | 617 / 617 (947 / 810) | 557 / 557 (942 / 810) | 472 / 472 (873 / 810) |
| 1200 | 617 / 617 (947 / 910) | 557 / 557 (942 / 910) | 472 / 472 (910 / 910, fits) |
| 1279 | 617 / 617 (989 / 989, fits) | 557 / 557 (989 / 989) | 472 / 472 (989 / 989) |
| 1280 | 617 / 617 (990 / 990, fits) | 557 / 557 (990 / 990) | 472 / 472 (990 / 990) |
| 1440 | 617 / 617 (1150 / 1150, fits) | 557 / 557 (1150 / 1150) | 472 / 472 (1150 / 1150) |

Screenshots of these widths: `artifacts/medina-r3/<locale>-<width>.png` (git-ignored).

Results on `4e1cb41` (frontend-ui, worktree root, 2026-12-06): `pnpm run format:check` exit 0; `pnpm lint` exit 0 (`i18n completeness: PASS (4 bundle(s), locales fr, en, ar)`); `pnpm typecheck` exit 0; `pnpm test` exit 0 — **366 passed / 0 failed** (api-client 5, eslint-plugin 116, i18n 36, ui 202, crm 7); `pnpm build` exit 0 — CSS 42.91 kB (8.58 kB gzip), JS 439.27 kB (141.46 kB gzip), `check-dist: PASS`. CI scripts not re-run by this agent (D2).

**Final nits round (2026-12-06)** — code APPROVE WITH NITS, QA re-check PASS:

| Commit | Item | Change |
|---|---|---|
| `c9b5705` | review Medium (pre-existing) | `.prettierignore`: root-only folders anchored (`/docs/`, `/products/`, `/src/`, `/tests/`, `/tools/`, `/artifacts/`). The unanchored `src/`, `tests/`, `tools/` matched every nested folder, so **`format:check` did not cover the web `src/`, `tests/` and `tools/` folders** (about 108 of 140 web files) in any earlier round; the root .NET `src/`/`tests/` stay ignored |
| `48133a1` | same | `pnpm format`, pure reformat: only `ui/src/components/DataTable.tsx` (one 112-character line) changed |
| `880113d` | L1 | R4-N1 / R4-N2 labels in `review3.test.tsx` and `data.test.tsx` match the review |
| `055b9fc` | N1 | French-default `formatAmount` assertion back in the D-28 formatting test |
| `5493ff0` | N2 | fade uses the logical `inset-bs-px` instead of `top-px` (built CSS has `inset-block-start:1px`) |

Negative check: an over-long line appended to `web/packages/ui/src/cn.ts` made `pnpm run format:check` exit 1 ("Code style issues found" for that file); reverted, exit 0 again.

Results on `880113d` (frontend-ui, worktree root, 2026-12-06): `pnpm run format:check` exit 0; `pnpm lint` exit 0 (`i18n completeness: PASS (4 bundle(s), locales fr, en, ar)`); `pnpm typecheck` exit 0 (5 packages); `pnpm test` exit 0 — **366 passed / 0 failed** (api-client 5, eslint-plugin 116, i18n 36, ui 202, crm 7); `pnpm build` exit 0 — CSS 42.93 kB (8.59 kB gzip), JS 439.27 kB (141.46 kB gzip), `check-dist: PASS`. CI scripts not re-run by this agent (D2).

**Follow-ups**

- **T07b (D-28):** mobile bottom tab bar — four main sections + "Plus" opening the navigation drawer (keyboard, RTL order, safe-area inset, `aria-current`, axe at 390 px).
- **T07b / T08 (D-28):** global search, notifications, ERP sync card in the sidebar and navigation counts, each when its API exists.
- **T07b (SR-1):** pass an opaque internal user id to `DensityProvider` (never the e-mail or login).
- **SR-4:** the existing S2 follow-up (CSP nonce) now also covers the new `UserMenu`.
- **N-2:** density sync across tabs (`storage` event) and server-side rendering safety of `DensityProvider`.
- **N-4:** component tokens declared at `:root` (scope review when more products use them).
- **N-5:** a class-level test for `Monogram` sizes.
- **Playwright (T07b–T09):** browser axe and keyboard checks at 1440 / 768 / 390 in fr/en/ar, including `scrollWidth <= clientWidth` at 1280 / 1440, the end fade at 768 (both directions), open menus, drawer, hover and focus-ring pixels, 400 % zoom.
