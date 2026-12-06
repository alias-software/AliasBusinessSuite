# M1 · T07b + T08 — API client, login, company switcher and accounts screens (Days 7–8, pulled forward in parallel to T03)

- Owner agent: `frontend-ui` · Reviewers: `code-reviewer`, `qa` (accessibility, states), `security-reviewer` (light: cookie/antiforgery handling, no secrets in JS)
- Branch: `m1/08-accounts-ui` (worktree `.claude/worktrees/m1-08`, from `main` @ 212da51) · Started 2026-12-06
- Sources: M1 milestone §3 (account fields and rules), §4 (API contract), §5 AT-M1-12/13; ADR-0005 (cookie session, antiforgery, no tokens in JS storage), ADR-0008 (problem details with field paths and message keys, pagination max 100, `Idempotency-Key`), ADR-0009 + docs/design/TOKENS.md (Médina, D-26), D-28 decisions (STATUS.md), T07a-handover.md (components, follow-ups)
- Acceptance links: **AT-M1-13** (Vitest part now; Playwright in T09) and the screen groundwork for **AT-M1-12**. The real backend arrives with T03/T05; until then the screens run against the contract with mocked responses **in tests and dev mode only**.

## Scope (in)
1. **API client** (`web/packages/api-client`): typed, hand-written from the §4 contract for now (T05 commits the OpenAPI document; the client is regenerated/checked against it then — keep types in one place to make that swap easy). Same-origin `fetch` with `credentials: "same-origin"`; antiforgery: fetch `/api/v1/auth/antiforgery` and send the token header on every state-changing request; `X-Alias-Company` header from the active company; RFC 9457 problem details mapped to typed errors (field paths + message keys, 401 → session expired flow, 403 → permission-denied, 404, 409, 422 `idempotency-key-reused`); `Idempotency-Key` (UUID per create attempt, reused on retry of the same attempt). No tokens or session data in `localStorage`/`sessionStorage`.
2. **Login screen** (fr default, en, ar-RTL): generic error message, lockout message key, busy state, keyboard-only use; after login load `/auth/me`.
3. **Session + company context**: `me` data (memberships, permissions per company); company switcher wired (T07a view component); active company kept in memory (+ optional per-user non-sensitive preference, like density); permissions drive the UI (ReadOnly sees no create action; direct create route shows PermissionDenied).
4. **Accounts**: list (search by name/code, pagination, pageSize ≤ 100), **create drawer** (fields and validation exactly per milestone §3: name 2–200, code ≤ 30, ICE exactly 15 digits as text, email ≤ 254, phone ≤ 30, city ≤ 100, country ISO-3166 default `MA`; server field errors mapped onto fields by path/message key; 409 duplicate code), detail view. New account appears in the list after create.
5. **States** (AT-M1-13): loading skeleton, empty list, API error with retry, permission-denied, offline banner — via the T07a components.
6. **Mock layer for dev and tests only**: e.g. MSW handlers or an in-repo fake transport keyed to the §4 contract, under `fixtures`/test folders that the T07a guards already exclude from production (`@source not "./fixtures"`, ESLint no-restricted-imports, `check-dist`). Synthetic data only.
7. **Tests** (Vitest + Testing Library + axe): client (antiforgery header, company header, problem-details mapping, idempotency key reuse on retry, 401/403 flows), login, switcher, list/search/pagination, create validation (each §3 rule), server error mapping, all AT-M1-13 states, fr/en/ar with `dir="rtl"`, keyboard paths, axe no serious/critical.
8. Docs: `docs/DEPENDENCIES.md` rows under a "T08" subsection for any new package; i18n keys complete in fr/en/ar; handover `docs/milestones/M1-tasks/T08-handover.md`.

## Rules
- Package versions exact via the pnpm catalog, `minimumReleaseAge` respected (published on or before 2026-11-22), licences recorded; no paid dependencies.
- Do not edit `src/**`, `tests/**` (.NET), migrations, `.claude/**`. CI-script changes only if a gate requires it — report first.
- Médina design system (D-26) and T07a components; use the frontend-design and UI/UX Pro Max skills for visual quality; logical properties only (RTL lint rule).
- Small conventional commits on `m1/08-accounts-ui`, each ending with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`; push the branch; do not open a PR or merge.
- Done = `pnpm` format:check, lint (incl. i18n completeness), typecheck, test, build (+ check-dist) all pass in the worktree; the lead runs `scripts/ci.sh` / `ci.ps1` from a full clone.

## Out of scope
Backend endpoints (T03/T05), Playwright end-to-end suites and responsive screenshots (T09), OpenAPI generation (T05), account edit/delete (not in M1).
