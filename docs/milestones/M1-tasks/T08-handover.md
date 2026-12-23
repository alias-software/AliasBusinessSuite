# M1 · T07b + T08 handover — API client, login, company switcher, accounts screens

- Branch `m1/08-accounts-ui` (worktree `.claude/worktrees/m1-08`), started on `212da51` (T07a merged), rebased by the lead onto `main` `f77d42e` before round 4. Brief: [T08-accounts-ui.md](T08-accounts-ui.md).
- Agent: `frontend-ui`. Started 2026-12-07; last update 2026-12-23 (review round 5, §7). Reviewed so far: code review (rounds 1–4; round 4 approved), security review and QA browser checks (rounds 2, 4 and the round 4 re-check); round 5 fixes are **not re-reviewed yet**.
- The backend does not exist yet: T03 (auth) is in progress and T05 (accounts API) has not started. Every screen runs against the contract below through an in-memory fake API, in tests and in a dev-only entry. **Nothing here has run against the real API.**

## 1. What was built

| # | Brief item | State | Commits |
|---|---|---|---|
| 1 | Typed API client `@alias/api-client` | done | `68ea8d7`, `9a4ef12` (T03 alignment) |
| 2 | Login screen fr/en/ar | done; no separate lockout message (T03 contract, see §2.1) | `9a4ef12`, `69b590f` (tests) |
| 3 | Session and company context, company switcher, permission-driven UI | done | `9a4ef12`, `69b590f`, `6835fb2` (tests) |
| 4 | Accounts: list, search, paging, create drawer (§3 rules), record, new account in the list | done | `9a4ef12`, `05970dd` (drawer focus return), `b1eb4f2`, `6835fb2` (tests) |
| 5 | AT-M1-13 states: loading, empty, error + retry, permission denied, offline | done (Vitest part) | `9a4ef12`, `6835fb2` |
| 6 | Mock layer for dev and tests only | done | `5ffdf9d`, `dc052a1`, `40348ce` |
| 7 | Tests (Vitest + Testing Library + axe) | done | `68ea8d7`, `5ffdf9d`, `e4dcb4a`, `69b590f`, `05970dd`, `6835fb2` |
| 8 | Docs | done: `docs/DEPENDENCIES.md` §7.10 (no new package), i18n complete, this file | this commit |

Brief: `b42fa39`. Lockfile importer entry for `@alias/api-client`: `a18bc4d`.

### 1.1 API client (`web/packages/api-client/src`)

- `contract.ts` is the single home of everything the web app assumes about the wire: paths, header names, JSON types, problem-type slugs, message keys and page sizes. T05 replaces it with the types generated from `openapi/crm.v1.json` and diffs them in one place.
- `client.ts`: `createApiClient({ fetch?, onUnauthenticated? })` with `login`, `logout`, `me`, `listAccounts`, `getAccount`, `createAccount`, `setCompany`, `resetAntiforgery`.
  - Every request uses `credentials: "same-origin"`, `cache: "no-store"` and `redirect: "manual"`; a 3xx answer is an error, not a sign-in page.
  - The antiforgery token is fetched lazily before the first state-changing request and cached in memory only. It is fetched again once if the server answers `antiforgery-invalid`, and dropped on login, logout and any 401.
  - The client sends `X-Alias-Company` on company-scoped calls only.
  - `pageSize` is clamped to 1–100.
  - Every JSON answer is checked by a runtime guard (`guards.ts`); anything unexpected becomes `invalid-response`.
- `errors.ts`: `ApiError` has a `kind`, plus `status`, `problemType`, `messageKey`, `fieldErrors` (normalised `{ field, messageKey, params }` from either the list form or the ASP.NET dictionary form), `traceId` and `retryAfter`.
- `idempotency.ts`: `createIdempotentAttempt()` makes one UUID per attempt, keyed by the canonical JSON of the body. A retry with the same values reuses the key; changed values get a new key; `settle()` after success or 422.
- `account-rules.ts`: the M1 §3 rules shared by the form and the fake server. Name 2–200 (required), code ≤ 30, ICE exactly 15 digits as text, e-mail ≤ 254 and valid, phone ≤ 30, city ≤ 100, country an ISO 3166-1 alpha-2 code (default `MA`). Values are trimmed and empty optional fields are omitted from the body.
- No token, session id or user data is written to `localStorage` or `sessionStorage`. The only stored values are display preferences: density (T07a) and the active company id per user (`alias.crm.company:<userId>`, a non-sensitive preference). A test asserts that nothing else is stored.

### 1.2 Screens (`web/apps/crm/src`)

- **Routing:** `routes.ts` and `Router.tsx`, a ~100-line History API router with no new package. Routes:
  - `/` redirects to `/accounts`;
  - `/accounts` (`?search=&page=`), `/accounts/new` and `/accounts/:uuid`;
  - anything else shows "Page introuvable".
- **Session** (`session/SessionProvider.tsx`):
  - Start-up probe: `GET /auth/me`. A 401 shows login and a network error shows "server unreachable" with Retry.
  - Any later 401 returns to login with "Votre session a expiré" and keeps the current path.
  - Sign-out sends `POST /auth/logout` with the antiforgery header.
  - Active company: the one the user picked, else the stored preference, else the first by name.
- **Login** (`auth/LoginScreen.tsx`):
  - Ink brand panel (Médina) and a form with e-mail (`autocomplete=username`, `dir=ltr`) and password (`current-password`, show/hide toggle with `aria-pressed`).
  - Busy button; on failure the password is cleared and focused.
  - One generic message for every 401; separate messages for 429, network and unexpected errors.
- **Shell** (`shell/CrmShell.tsx`): T07a `AppShell` with the "Comptes clients" nav, the `CompanySwitcher` wired to memberships (role names translated), the `LanguageSwitcher` and the `UserMenu` with sign-out. A company switch remounts the page, goes to `/accounts` and announces "Société active : …".
- **Accounts:**
  - `accounts/AccountsPage.tsx`:
    - T07a `DataTable` (card list on mobile) with search (300 ms debounce or Enter, kept in the URL), `Pagination` and a page size of 25.
    - States: loading skeleton, empty (with the create action only if allowed), no search results (with a clear-search action), error (with Retry and the support reference) and permission denied.
    - A newly created account is pinned first on page 1 with a "Nouveau" badge, whatever the sort.
  - `accounts/AccountCreateDrawer.tsx`:
    - Client-side §3 checks with field errors, a summary alert and focus on the first invalid field.
    - Server field errors are mapped onto fields; a 409 duplicate code goes on the code field.
    - The idempotency key is reused on retry.
    - Separate messages for in flight, key reused, forbidden, network and unexpected (with the reference).
  - `accounts/AccountDetailDrawer.tsx`: shows the record, with "Compte introuvable" for a 404 (including another company's id) and permission denied for a 403.
- **Permissions:**
  - Without `crm.accounts.read`, the page shows permission denied and makes no API call.
  - Without `crm.accounts.create`, there is no create action, and `/accounts/new` shows permission denied with no request and no dialog.
- **Design system changes (`@alias/ui`):**
  - `UserMenu` gains `onSignOut`.
  - `DrawerContent` gains `media`.
  - **`DrawerContent` now returns focus to the element that opened it** when there is no `DrawerTrigger` (route-driven sheets). Without this, focus went to `<body>`; `05970dd` includes a test that fails without the fix.
  - Auth layout tokens were added in `tokens.css`.

### 1.3 Fake API and dev entry (dev and tests only)

- `@alias/api-client/fixtures`, `createFakeApi()`, implements the contract below in memory with synthetic data:
  - companies "Atlas Démo SARL" (28 accounts) and "Oasis Démo SA" (1 account);
  - six users `<login>@demo.alias.example` with the pass phrase `synthetic demo only`: `tenant.admin`, `sales.manager`, `sales.rep`, `read.only`, `multi.company` (SalesRep in Atlas, ReadOnly in Oasis) and a user with no company.
  - Test hooks: `failNext`, `hold`, `expireSession`, `setRoles`, `signIn`. Every answer carries the header `x-alias-fake-api`.
- Dev entry: `pnpm --filter @alias/crm dev`, then open `/fixtures/dev.html`. Options:
  - `?as=sales.rep` starts signed in;
  - `?latency=600` delays every answer (in ms);
  - `?lang=ar`;
  - `?path=/accounts/new` sets the starting route.

  The app routes on real paths, so a reload leaves the fake API; reopen `/fixtures/dev.html` instead.
- Production guards:
  - ESLint `no-restricted-imports` on `**/fixtures/**` for application code.
  - Tailwind `@source not "./fixtures"`.
  - `scripts/check-dist.mjs` now also rejects `dev.html`, `x-alias-fake-api` and `demo.alias.example` (`dc052a1`). **Verified negatively:** importing the fake API into `src/main.tsx` made `pnpm build` fail on those markers. The import was then removed.

## 2. API contract assumptions (the backend must match these, or `contract.ts` must change)

All paths are under `/api/v1`, on the same origin as the SPA. The session is a cookie; the SPA never sees a token other than the antiforgery request token. JSON is camelCase.

### 2.1 Auth — the T03 contract (lead, from `tests/Alias.Crm.IntegrationTests/Auth/T03Contract.cs` on `m1/03-auth`)

| Call | Request | Success | Failures the UI handles |
|---|---|---|---|
| `POST /auth/login` | `{"userName","password"}`; the e-mail is the user name; no antiforgery header (anonymous) | 200 or 204, body ignored, then `GET /auth/me` | **401 problem+json, identical for unknown user, wrong password, locked out and disabled.** The UI shows one generic message and never distinguishes lockout. 429 shows a generic "too many attempts" message. |
| `POST /auth/logout` | antiforgery header | 204 | 401 is treated as already signed out |
| `GET /auth/me` | — | `{"user":{"id","userName","displayName"},"memberships":[{"companyId","companyName","roles":[],"permissions":[]}]}` | 401 means signed out (start-up probe) or session expired (afterwards) |
| `GET /auth/antiforgery` | authenticated only (anonymous: 401) | `{"requestToken","headerName":"X-XSRF-TOKEN"}`; `headerName` is optional and defaults to `X-XSRF-TOKEN` | — |

- The UI checks permission strings `crm.accounts.read` and `crm.accounts.create` per company, from `memberships[].permissions`. Role names `TenantAdmin`, `SalesManager`, `SalesRep` and `ReadOnly` get translated labels; other role names are shown as sent.
- Header `X-Alias-Company: <company GUID>` goes on every company-scoped call (`/crm/**`). It is never sent on `/auth/**`.
- Status order and codes the UI relies on:
  - 401 is checked first;
  - a bad or missing antiforgery token gives 400;
  - a company that is not one of the user's memberships gives 403;
  - a malformed company header gives 400;
  - a permission endpoint called without the company header gives 403.
- Every error is `application/problem+json`. The API **never redirects**; a 3xx is a client error.
- **Antiforgery rejection (round 3; replaces the review F1 fallback of `1d9f2f2`):** T03 now pins `type /problems/antiforgery-invalid` (`auth.antiforgery_invalid`). The client fetches a new token and retries the same request once (same body and `Idempotency-Key`) **only** for that slug. Any other 400 (validation-failed, company-header-invalid, bad-request, ASP.NET's generic RFC 9110 type, no type, an unknown slug) goes to the caller with no retry and the cached token kept. A second `antiforgery-invalid` goes to the caller with no second retry.
- The session lasts 8 h sliding and 12 h absolute (server side). A 401 from any call after start-up returns to login with the session-expired message and keeps the current path.
- The web app has no lockout message key. The brief's "lockout message key" was dropped on purpose because of the T03 rule.

### 2.2 Accounts (M1 §3/§4; T05 must match or change `contract.ts`)

- `GET /crm/accounts?search=&page=&pageSize=`:
  - `search` (trimmed, omitted when empty) matches name or code;
  - `page` is 1-based;
  - `pageSize` is 1–100; the UI sends 25, and over 100 gives 400.
  - Answer: `{"items":[Account],"page","pageSize","totalCount"}`.
  - Order is decided by the server; the fake sorts by name.
- `GET /crm/accounts/{id}` returns 200 `Account`. An unknown id **or another company's id** gives 404 (AT-M1-06).
- `POST /crm/accounts`:
  - Headers: `Idempotency-Key: <uuid>`, the antiforgery header and `X-Alias-Company`.
  - Body: `{"name","code?","ice?","email?","phone?","city?","countryCode"}`, trimmed, with empty optionals omitted. There is never a `companyId` in the body.
  - Answers: 201 (or 200) `Account`.
  - Same key and same body replays the original answer.
  - Same key with a different body gives **422** with `type …/idempotency-key-reused`.
  - The same key still in flight gives **409** with `type …/idempotency-request-in-flight` (or any 409 that has `Retry-After` and is not a duplicate code).
- `Account`: `{"id","name","code","ice","email","phone","city","countryCode","source":"manual"|"erp","createdAt","updatedAt"}`.
  - Optional fields may be `null` or absent.
  - ICE is a string of 15 digits (leading zeros kept).
  - Dates are ISO 8601 UTC.
  - `countryCode` is ISO 3166-1 alpha-2.

### 2.3 Problem details (RFC 9457, ADR-0008)

- `type`: only the **last path segment** is used, so the host name does not matter (T03 sends `/problems/<slug>`). The client maps problems **by slug only**; the server's top-level `messageKey` (dotted snake_case, canonical on the server, lead decision) is never branched on or shown. Slugs (each has a user message in fr/en/ar under `crm:problems.<name>`, round 3):
  - T03 host: `invalid-credentials`, `validation-failed`, `unsupported-media-type`, `unauthenticated`, `forbidden`, `company-header-invalid`, `antiforgery-invalid`, `rate-limited`, `not-found`;
  - framework problems: `bad-request`, `unauthenticated`, `forbidden`, `not-found`, `method-not-allowed`, `conflict`, `unsupported-media-type`, `rate-limited`, `internal-error`;
  - T05 assumptions: `duplicate-code`, `idempotency-key-reused`, `idempotency-request-in-flight`.
- `traceId` (or else `correlationId`, review F2) is shown to the user as the support reference. `title` and `detail` are never shown (they are not localised).
- `errors` can take either form:
  - the list form `[{"field":"ice","messageKey":"validation.ice","params":{"max":30}}]`;
  - the ASP.NET dictionary form `{"Ice":["validation.ice"]}`.

  Field paths are normalised to camelCase (`Ice` becomes `ice`, `$.name` becomes `name`).
- Message keys the UI translates:
  - `validation.required`, `validation.minLength` (`min`), `validation.maxLength` (`max`);
  - `validation.email`, `validation.ice`, `validation.countryCode`, `validation.pageSize`;
  - `crm.accounts.codeDuplicate`.

  Any other key shows the generic "Cette valeur n'est pas valide." text, never the raw key.
- A 409 with `type …/duplicate-code` (or a 409 field error on `code`) is shown on the code field.

## 3. Actual results (2026-12-08, worktree root, after review round 2, run at `d598dc5`)

| Command | Exit | Output |
|---|---|---|
| `pnpm run format:check` | 0 | "All matched files use Prettier code style!" |
| `pnpm lint` | 0 | ESLint `--max-warnings 0` in all packages; "i18n completeness: PASS (4 bundle(s), locales fr, en, ar)" — crm 95 keys (corrected in round 3: this run reported 95, not 91), ui 47, common 11, fixture 52 × fr/en/ar |
| `pnpm typecheck` | 0 | `tsc` clean in all packages |
| `pnpm -r --no-bail test` | 0 | **549 passed, 0 failed** |
| `pnpm build` | 0 | Vite build, then "check-dist: PASS (no fixture code or files in dist)" |

Per-package test counts from `pnpm -r --no-bail test`:

| Package | Test files | Tests |
|---|---|---|
| api-client | 4 | 96 |
| eslint-plugin | 2 | 116 |
| i18n | 4 | 36 |
| ui | 15 | 211 |
| crm | 5 | 90 (`App.test.tsx` 23, `accounts.test.tsx` 46, `routes.test.ts` 16, `AppErrorBoundary.test.tsx` 3, Médina fixture 2) |

Earlier runs also exited 0: `dc052a1` and `309f610` (493 tests) and `692f5eb` (509 tests, after review pass 1). This run follows review round 2; format:check, lint (i18n completeness PASS), typecheck and build (check-dist PASS) all exited 0. Unit axe now enables `label-content-name-mismatch`, but jsdom has no layout, so the rule cannot see the visible text; the shell test asserts the label prefix directly and the browser run stays authoritative.

What the tests cover:

- **Client:** paths and headers; credentials; antiforgery fetch, caching and retry; company header; problem mapping (both `errors` forms, every status); 3xx; guards; idempotency key reuse.
- **Fake server:** its rules match §3/§4.
- **Login:**
  - keyboard-only tab order; required fields;
  - the generic 401 message (including a locked account), 429, network errors and the busy state;
  - Arabic RTL, autocomplete and the password toggle.
- **Session:** expiry returns to login on the same path; sign-out with the token; storage holds preferences only.
- **Shell:** Arabic switch; density per user; not found; no company.
- **Accounts list:**
  - loading skeleton, then rows and the count; company header and page size 25;
  - search by Enter and by debounce, in the URL; no results with clear;
  - page 2 and `pageSize` ≤ 100;
  - empty state with the create action; error with reference and Retry; network error; 403 means permission denied; offline banner;
  - axe in fr and ar (RTL).
- **Permissions:** ReadOnly has no create action; `/accounts/new` as ReadOnly is denied with no POST; a role without read is denied with no list call.
- **Create:**
  - autofocus on the name and `MA` preselected; Escape returns to the list;
  - every §3 rule with the error summary and focus; field-only error clearing;
  - success: body, `Idempotency-Key`, `X-XSRF-TOKEN` and company header; toast; the new account pinned first with "Nouveau";
  - server errors: field mapping (dictionary form, unknown key shows the generic text); 409 duplicate code on the field;
  - retry after a network error reuses the key (one account created); changed values get a new key;
  - in-flight, key reused, 403 and 500 with reference;
  - Arabic RTL; axe.
- **Record:** shows the §3 fields; closing returns focus to the link; another company's id gives "not found"; a malformed id gives "page not found" with no call.
- **Switcher** (multi-company user): header, accounts, ReadOnly in Oasis has no create action, and the choice is remembered.
- **Design system (ui):** sign-out item; drawer media; drawer focus return.

### Screenshots (git-ignored)

Saved under `web/apps/crm/test-results/t08/`, captured from the dev entry with the Playwright-installed Chromium headless shell (`--screenshot --window-size`, CLI). These are not Playwright tests.

- `accounts-{fr,en,ar}-{1440,768,390}.png`
- `login-{fr,en,ar}-{1440,768,390}.png`
- `create-{fr,ar}-{1440,768,390}.png`
- `record-fr-{1440,768,390}.png`
- `readonly-new-fr-1440.png`

The CLI cannot interact, so open menus, error states and hover were not captured.

## 4. Limits and follow-ups

- **Not run against a backend.** T03 and T05 must pass §2, or `contract.ts` changes in the same PR as the backend. The fake API is not evidence that the server behaves this way.
- **T05 / OpenAPI swap:**
  - Generate types from `openapi/crm.v1.json` and replace the types in `contract.ts`, keeping the constants: paths, headers, slugs and message keys.
  - Diff the generated types against §2.2 and §2.3.
  - Add a test that fails when the committed document and `contract.ts` disagree.
  - Decide the `errors` form (list or dictionary): the client accepts both, so pick one.
- **T09 Playwright:**
  - Run the login → list → create → record flows in fr/en/ar at 1440/768/390 against the compose backend, with browser axe, keyboard-only checks and focus-ring pixels.
  - Cover the T07a Playwright follow-ups (table tab stop when overflow changes, end fade, 400 % zoom).
  - Check that the session-expired redirect keeps the path.
  - Check the switcher at 390 px: the company name is truncated to one letter in the header. Its accessible name and menu show the full name, but the active company is not visible on a phone. **UX follow-up: show it in the page header or the menu trigger on mobile.**
- **D-28 bottom tab bar on mobile is not built:** M1 has one section, so a one-tab bar would be a placeholder. The mobile navigation stays the T07a menu button.
- **Owner question:** EH (Western Sahara) is hidden from the country picker list, but the code is still accepted and displayed. The owner decides the list.
- **S2** (CSP nonce for the Radix scroll-lock `<style>`) is still open. It affects the drawers and menus used here.
- **Brief deviation:** there is no lockout message key (§2.1, the T03 rule). The `check-dist.mjs` markers were extended; this is a build-script hardening, not a CI change.
- **Web storage on sign-out (T08-S1, `0586e8a`):** an explicit sign-out removes `alias.crm.company:<userId>`. The density preference (`alias.ui.density:<userId>`) stays, because it is a non-sensitive display choice that is also kept across sessions. A session that expires (no explicit sign-out) keeps both. A stored company is used only if it is one of `me().memberships`; otherwise the first membership by name applies, and a test covers this.
- Review pass 1 fixes:
  - F1 and F2: `1d9f2f2`;
  - QA-T08-01, a 30 s timeout on the ESLint config-wiring tests: `90b4fb1`;
  - T08-S1: `0586e8a`;
  - T08-S2, `navigate` and the dev entry `?path=` reject backslashes: `e7f262c`;
  - T08-S3, `mailto:` only for §3-valid addresses without URL delimiters, otherwise plain text: `692f5eb`.

  F4 (the ICE `[0-9]` rule) is a T05 backend item; F4 and F5 are unchanged, as the lead decided.
- Review round 2 fixes (code review, security, QA browser):
  - M1/S7 `6b278b7`: bad percent-encoding in `/accounts/{id}` is "page not found"; a last-resort error boundary shows a localized message and a reload action; NotFound sets the document title.
  - M2 `b3ada3b`: a 409 with only the `duplicate-code` type lands on the code field.
  - L1 `fc78551`: the drawer records its focus opener when it opens, not when it mounts.
  - S4 `642dd7e`: an antiforgery `headerName` equal (case-insensitive) to `X-Alias-Company`, `Idempotency-Key`, `Accept` or `Content-Type` is ignored and `X-XSRF-TOKEN` is used. Item 8: `Accept: application/json` was already sent on every request; a test now covers all six calls.
  - QA F1 `3b0e99f`: the home link's visible text is "ALIAS CRM" (a real space), a prefix of its label.
  - QA F3 `d0c6461`: the company, language and user menus are not modal, so the page is not aria-hidden while they are open. This also removes their scroll-lock `<style>` (helps S2).
  - QA F2 `2678e7d`: the DataTable scroller is `position: relative`; the account name column is capped (`--alias-table-name-max-width`, 22rem), truncates, carries the full name in `title` and sits in `<bdi>`; drawer titles and record values wrap long words.
  - QA F5 `2002dc1`, `04d4b93`: length messages are ICU plurals (`count`). Arabic: 2 → "حرفين", 3–10 → "أحرف", 11–99 → "حرفًا", 100/200 → "حرف" (CLDR `other`; hundreds take the singular, so "200 حرف" rather than "حرفًا").
  - L3 and nits `bc75857`: a page past the end goes to the last page (shown as loading meanwhile); `page` accepts digits only; a create that finishes after the drawer was closed still shows the toast and refreshes the list but does not navigate.
  - QA F4 `55b7a9d`: the active company name stays visible (truncated, `--alias-switcher-name-max-width`) at 390 px.
  - L2 `0c759cf`: stronger tests (expiry on `?page=2` and on a record returns there; a shell company switch closes an open record; a 400 on login is not retried; a 403 in the record). F6 `d598dc5`: the state tests carry "AT-M1-13" in their names.

  Re-review requested. Dev server for QA: `http://localhost:5191/fixtures/dev.html?as=sales.rep` (worktree m1-08).

## 5. Review round 3 (2026-12-22, code re-review of `ae9f7a2..c6f2b0c`, verdict CHANGES REQUIRED)

### 5.1 Fixes

| Finding | Fix | Commit | Tests |
|---|---|---|---|
| F-R2-1 (Medium) focus fell to `<body>` when the create drawer closed | `DrawerContent` gains `initialFocusRef`: `onOpenAutoFocus` records the opener, prevents the default and focuses the ref. The create sheet uses it instead of `autoFocus` on the name field (with `autoFocus`, Radix never fired `onOpenAutoFocus`). | `3c28b2a` | ui `t08.test.tsx` "initial focus (review F-R2-1)"; crm `accounts.test.tsx`: focus "Nouveau compte", Enter, then Escape / Annuler / a successful create → `document.activeElement` is the link (3 tests, all three fail with the old `autoFocus`, checked). Record drawer and mobile menu focus-return tests still pass. |
| F-R2-2 (Low) raw `validation.minLength` for a length error without a numeric bound | `toFieldError` converts a finite numeric string bound to a number; a missing, other-bound-only or non-numeric bound maps to `validation.invalid`; only the bound is interpolated. | `99f0f84` | new `messages.test.ts` (12): `{"min":"2"}`, `" 100 "`, missing params, `{}`, other bound only, `"two"`, `""`, `"Infinity"`, and rendering in fr/en/ar never shows `validation.` |
| F-R2-3 (Low) tokens | `--alias-switcher-name-max-width` → `--alias-company-switcher-name-max-width` in its own commented group; `max-w-48` / `sm:max-w-48` → `--alias-company-switcher-name-max-width-wide` (12rem). TOKENS.md lists both and `--alias-table-name-max-width`. | `23d66cb` | `tokens.test.ts`: the switcher uses only defined tokens, no raw `max-w-<n>`, no old name |
| N1 crash screen without `<h1>` or title | `StateMessage`/`ErrorState` accept `headingLevel={1}`; the crash screen uses it and sets `document.title` (`crash.documentTitle`, fr/en/ar). | `030e46d` | `AppErrorBoundary.test.tsx` fr/en/ar: h1 and title |
| N2 key count | §3 corrected (95 keys at round 2). | this commit | lint output below (112 now) |
| N3 closed in-flight create dropped a new draft | The sheet passes `{ closed }` (an instance flag set on unmount) to `onCreated`; the page navigates only if that sheet is still open. | `3c28b2a` | `accounts.test.tsx` "keeps a new create sheet open when an earlier, closed create completes (review N3)" plus the round-2 nit test |
| N4 | accepted, no change | — | — |
| T03 slugs | `problemTypes` gains `company-header-invalid`, `unsupported-media-type`, `bad-request`, `method-not-allowed`, `conflict`, `internal-error`; `problemTypeName(slug)`. | `1fcc592`, `845d692` | `client.test.ts` "problem type slugs" (13 slugs + unknown) |
| Localised slug messages | `problemMessageKey(error)` → `crm:problems.<name>` for all 16 slugs (fr/en/ar). Shown where the UI otherwise had generic text: list and record error states (description), the create sheet's "not created" alert and the sign-in "did not complete" alert (second line). | `6bb9b9c`, `0dbf2b2` | `problems.test.ts` (20): every slug, every locale, distinct texts; list 400 `company-header-invalid`; create 500 `internal-error` with reference; sign-in 415 `unsupported-media-type` |
| Antiforgery retry only on `antiforgery-invalid` | The F1 fallback is removed. | `1fcc592` | `client.test.ts`: six other 400 shapes on a POST are not retried and keep the token; second `antiforgery-invalid` not retried; login and GET 400 not retried |
| Fake API = T03 host | Bad sign-in 401 `invalid-credentials` (`auth.login.failed`); body without user name/password 400 `validation-failed` (`auth.login.invalid_request`); T03 order 401 → company header on every authenticated request that carries it (400 `company-header-invalid` for malformed/empty GUID or several values; 403 `company.access_denied` for a non-member) → endpoint permission (403 `auth.forbidden`, also with no company) → antiforgery (400) → endpoint; top-level `messageKey` and `traceId` on every problem. The create sheet maps a type-only duplicate by slug only. | `6fced23`, `1dd3669` | `fake-server.test.ts` "T03 problem contract" (10 tests, 19 cases) |
| QA: console 404 on `fixtures/dev.html` | It was the browser's implicit `/favicon.ico` (CDP network capture). `public/favicon.svg` (current Médina mark, placeholder until D-14) is linked from `index.html`, `dev.html` and `medina.html`. | `72f6442` | CDP capture after the fix: no 4xx on `dev.html?as=sales.rep`, `dev.html?lang=ar`, `medina.html` |

### 5.2 Actual results (worktree root, at the last round-3 commit)

| Command | Exit | Output |
|---|---|---|
| `pnpm run format:check` | 0 | "All matched files use Prettier code style!" |
| `pnpm lint` | 0 | ESLint `--max-warnings 0` in all packages; "i18n completeness: PASS (4 bundle(s), locales fr, en, ar)" — crm 112 keys (95 + 16 `problems.*` + `crash.documentTitle`), ui 47, common 11, fixture 52 × fr/en/ar |
| `pnpm typecheck` | 0 | `tsc` clean in all packages |
| `pnpm -r --no-bail test` | 0 | **624 passed, 0 failed**: api-client 4 files / 129, eslint-plugin 2 / 116, i18n 4 / 36, ui 15 / 213, crm 7 / 130 (`App` 24, `accounts` 52, `problems` 20, `routes` 16, `messages` 12, `AppErrorBoundary` 4, Médina fixture 2) |
| `pnpm build` | 0 | Vite build, then "check-dist: PASS (no fixture code or files in dist)"; `dist/favicon.svg` present |

### 5.3 Limits

- Still **not run against a backend**; the fake now mirrors the T03 problem contract, but it is not evidence that the host behaves this way. The T03 problem shapes were read from `origin/m1/03-auth` (`T03Contract.cs`, `Problems.cs`, `CompanyContextMiddleware.cs`, `AliasWebHostExtensions.cs`).
- **Field-level message keys** (`validation.minLength`, `validation.countryCode`, `crm.accounts.codeDuplicate`, …) are unchanged camelCase T05 assumptions. If the lead's "dotted snake_case is canonical" decision also covers field keys, T05 and `serverMessageKeys` must change together (e.g. `validation.min_length`); the CRM top-level keys used by the fake (`request.validation_failed`, `crm.accounts.code_duplicate`, `idempotency.key_reused`) are assumptions too.
- No new browser run: axe, keyboard and the three widths were not re-run in a browser for round 3 (jsdom axe only). T09 covers the browser run; QA may re-check the focus return and the favicon.
- The favicon reuses the placeholder Médina mark with two hard-coded hex values (a static SVG cannot read CSS tokens); replace it with the owner's logo (D-14).

## 6. Review round 4 (2026-12-22, QA browser re-check and code review of round 3)

### 6.1 Fixes

| Finding | Fix | Commit | Tests |
|---|---|---|---|
| H1 (High) at 390 px a multi-company user lost the language switcher and the user menu (sign-out), clipped by the `overflow-hidden` header row (fr: pushed off the end; ar: at x < 0) | Design-system pattern (TOKENS.md "Header band"): the row is never `overflow-hidden`; the end-side group (`shrink-0`) never shrinks, the brand link is the only item that shrinks (`min-w-0`, `overflow-x-clip`). Every header control is a 44 × 44 px target (new token `--alias-shell-header-control-size` 2.75rem: menu button, company switcher, language switcher, user menu). Below 640 px the brand shows the arch mark + "CRM" (`Logo wordmarkClassName`; link name stays "ALIAS CRM — accueil") and the company switcher shows the company's **arch monogram** (initials, like the user menu's round monogram): full name in the accessible name, the `title` and the menu (radio items, active one checked). Icon, name (`--alias-company-switcher-name-max-width` 12rem) and chevron from 640 px; language name from 768 px. The switcher is named by its content (hidden full label + aria-hidden visible name), not `aria-label`, because browser axe 4.14 flagged `label-content-name-mismatch` (serious) for the visible initials. | `e140566` | ui `review4.test.tsx` (14): fr and ar, no header control is `hidden` or inside an `overflow-hidden` ancestor; each has the 44 px token; no element in the band has `overflow-hidden`; end group `shrink-0`, brand `min-w-0`; wordmark `hidden sm:inline` only with a product name; language name `hidden md:inline`; user menu with/without user; switcher monogram `sm:hidden`, name `hidden sm:inline` + token, no `aria-label`, menu lists both companies with the active one checked; `tokens.test.ts`: token ≥ 44 px, not density-dependent, ≤ header height, used by the four components, no `min-h-11`, old `-wide` token gone. `t08.test.tsx` F4 test revised to the monogram behaviour. |
| H1, found in the browser run: "Aucune société disponible" (user without a company) pushed the controls out at 320–390 px; the loading bar was 96 px | Below 640 px: icon only, the text kept for assistive technology (`sr-only sm:not-sr-only`) and in `title`; loading bar from 640 px. | `9a2c40c` | `review4.test.tsx` (2) |
| Found in the browser run: French pagination ("Page précédente" + "Page suivante") made the page scroll horizontally at 320 px | The button group wraps (`flex-wrap`). | `e140566` | `review4.test.tsx` (1); browser `scrollWidth` 320 at 320 px |
| L1 (Low) single company squeezed to "A…" (~15 px) at 390 px | Same pattern: arch monogram below 640 px (static, `title` = name, sr-only "Société : …"), name capped by the token from 640 px. | `e140566` | `review4.test.tsx` L1 fr/ar |
| L2 (Low, axe moderate `page-has-heading-one`) not-found and no-company pages had no h1; no-company title was "ALIAS CRM" | `NotFound` renders `EmptyState headingLevel={1}`; new `NoCompany` renders `PermissionDenied headingLevel={1}` and sets `document.title` from `company.noneDocumentTitle` (new key, fr/en/ar). | `70dcab6` | `App.test.tsx` (6): fr/en/ar h1 + title for both pages, jsdom axe |
| N-1 antiforgery refresh+retry for any request | `sendsAntiforgery(request)` (state-changing and not sign-in) decides both sending the token and the single refresh+retry. | `fde7c6b` | `client.test.ts` (3): sign-in and GET answered `antiforgery-invalid` → one call, no token fetch; sign-out still refreshes and retries once with the new token |
| N-2 fake compared company ids inconsistently | The header is matched to a membership case-insensitively once; the membership's id is the company of every lookup (list, detail, create, duplicate codes, idempotency scope). | `7977691` | `fake-server.test.ts`: upper-case header lists the same accounts, reads a detail, creates; lower-case replay is `Idempotent-Replayed`; duplicate code detected across cases |
| N-3 `finiteNumber` accepted "0x10", "1e2", negatives, fractions | `lengthBoundValue`: a non-negative safe integer or a `/^\s*\d+\s*$/` string. | `2b71dc3` | `messages.test.ts` (+10): hex, exponent, negative number/string, fraction number/string, binary, "+2", 2^53 → generic message; 0 / "0" accepted |
| N-4 fake 404 for a known path with another method (**superseded in round 5 L-1**: the fake now answers 401/403 from the deny-all fallback policy, §7) | `allowedMethods(path)`: 405 `method-not-allowed` (`error.method_not_allowed`, `Allow` header, `traceId`) after authentication and the company check, before permission and antiforgery (the framework's 405 endpoint has neither); unknown paths stay 404. | `7977691` | `fake-server.test.ts`: DELETE/PUT on accounts, POST `/auth/me`, GET `/auth/logout`, DELETE `/auth/antiforgery` → 405; `Allow: GET, POST`; DELETE `/crm/unknown` → 404 |
| N-5 stale handover header | Header updated (base, dates, review state). | this commit | — |
| Field-level wire keys | Unchanged on purpose (lead decision D-34: they move to dotted snake_case in the T05 PR with the server). | — | — |

### 6.2 Actual results (worktree root, at `2b71dc3`, before this docs commit)

| Command | Exit | Output |
|---|---|---|
| `pnpm run format:check` | 0 | "All matched files use Prettier code style!" |
| `pnpm lint` | 0 | ESLint `--max-warnings 0` in all packages; "i18n completeness: PASS (4 bundle(s), locales fr, en, ar)" — crm 113 keys (+ `company.noneDocumentTitle`), ui 47, common 11, fixture 52 × fr/en/ar |
| `pnpm typecheck` | 0 | `tsc` clean in all packages |
| `pnpm -r --no-bail test` | 0 | **660 passed, 0 failed**: api-client 4 files / 134, eslint-plugin 2 / 116, i18n 4 / 36, ui 16 / 228, crm 7 / 146 |
| `pnpm build` | 0 | Vite build, then "check-dist: PASS (no fixture code or files in dist)" |

### 6.3 Browser evidence (Chromium headless shell from the local Playwright 1.64.1 install, scripted, dev server on port 5191; not committed Playwright tests)

- **Header geometry**, `multi.company`, `sales.rep`, `no.company` × fr, ar × 320, 390, 640, 768, 1440 px (30 runs): every header control (menu, home, company, language, user) is inside the viewport, hit-testable at its centre (`elementFromPoint`) and at least 44 × 44 px; page `scrollWidth` equals the viewport width in all 30. Before the fix at 390 px: fr language x = 395–435 and user menu x = 439–485 (viewport 390), ar x = −42 and −92.
- **Keyboard** at 320 and 390 px, fr and ar: Tab goes skip link → menu → home → company → language → user menu with the header row never scrolled (`scrollLeft` 0); Enter opens the user menu and "Se déconnecter" / "تسجيل الخروج" is fully in view; the company menu lists both companies with the active one checked, fully in view.
- **axe-core 4.14** (all default rules) on the accounts page, `multi.company` and `sales.rep` × fr, en, ar × 320, 390, 768, 1440 (24 runs), not-found and no-company × fr, en, ar × 390, 1440 (12 runs): **0 violations of any impact**, one h1 each, localized titles. With a header menu open: only moderate `region` (the portalled menu sits outside the landmarks; best practice, pre-existing). Sign-in page: moderate `region` ×4 (brand panel text outside a landmark; pre-existing, unchanged here); the language switcher there is 44 × 44 at 320/390 px.
- Screenshots and logs are in the agent scratchpad (not in the repo): `header-<user>-<fr|ar>-<320|390|640|768|1440>.png`, `usermenu-*`, `companymenu-*`, `login-*`, `state-*`, `header-measure.json`, `axe-sweep.txt`, `keyboard-menus.txt`.

### 6.4 Limits

- Still **not run against a backend**. (Corrected in round 5 L-1: the round 4 405 answer was wrong for the T03 host, whose deny-all `FallbackPolicy` answers 401/403 first; see §7.)
- Below 640 px the active company is shown as its initials, not its name; two companies with the same initials look alike in the header until the menu is opened (the menu shows full names and the role). Owner approval of this representative pattern is pending with the other M1 screens.
- The 44 px header targets apply at every density (by design); the rest of the compact density is unchanged.
- The sign-in page's moderate axe `region` finding and the portalled-menu `region` finding are not fixed (best practice, pre-existing; candidates for T09).
- The browser checks are scripted runs, not committed Playwright tests; T09 owns the Playwright suite.

## 7. Review round 5 (2026-12-22/23, QA browser re-check and code review of round 4, which was approved)

### 7.1 Fixes

| Finding | Fix | Commit | Tests |
|---|---|---|---|
| L-1 (Low, lead decision) and D6 (Low): the fake answered 405/404, and 400 `antiforgery-invalid` for a non-GET to an unknown path | The fake mirrors the T03 host's deny-all `FallbackPolicy` (PermissionPolicies.Configure), applied by the authorization middleware before antiforgery to any request without an endpoint of its own (unknown route, or a known path with another method): **401 `unauthenticated` (`auth.required`) signed out, 403 `/problems/forbidden` (`auth.forbidden`) signed in**, never 404/405, no `Allow` header. Order: 401 → company header 400/403 → fallback 403 → permission 403 → antiforgery 400 → endpoint. The client keeps the `not-found` / `method-not-allowed` slug handling (framework problems stay in the contract); `fakeProblemMessageKeys.routeNotFound` / `methodNotAllowed` are kept for the contract but no longer produced. | `fab19ba` | `fake-server.test.ts` (+3, one replaced): signed out — DELETE accounts, GET `/auth/logout`, GET `/auth/login`, GET/POST `/crm/unknown`, PATCH `/unknown` → 401; signed in — DELETE/PUT on accounts, POST `/auth/me`, GET `/auth/logout`, GET `/auth/login`, DELETE `/auth/antiforgery`, GET `/crm/unknown`, GET `/unknown`, POST `/crm/unknown` **without** antiforgery, DELETE accounts without company → 403 `auth.forbidden`, no `Allow`; bad / non-member company header on an unknown path → 400 / 403 `company.access_denied` first; problem-contract table: GET `/crm/unknown` → 403 |
| L-3 (Low) empty or symbols-only names gave an empty arch; NFD names split ("Socie\u0301te\u0301 Atlas" → "ST") | `initialsOf`: `normalize("NFC")`, `\p{M}` in the word continuation class, the initial keeps its combining marks. `Monogram`: no initials → building icon (arch) or person icon (round) in the same shape (`data-slot="monogram"`). | `eddb593` | `review5.test.tsx`: 9 initials cases (NFD, accented, Arabic "شا", empty, blanks, symbols, digits); icon fallback for arch and round |
| D1 (Medium, WCAG 1.4.10) at 320 × 200 / 320 × 256 the user menu was taller than the space below the header; sign-out clipped | Shared `menuContentClassName`: `max-h-(--radix-dropdown-menu-content-available-height)` + `overflow-y-auto` + `overscroll-contain` (company, language and user menus). Focus moves scroll the focused item into view (Radix focus without `preventScroll`). | `aad9fa8` | `review5.test.tsx`: class pinned; all three menus use it (fr, ar); keyboard Enter + End focuses sign-out; `tokens.test.ts` (+1) |
| D2 (Medium) below 640 px long company names were truncated in the menu, the only place the full name shows | Menu item name and detail wrap (`wrap-break-word`, no `truncate`, no per-item `title`); menu width capped by the new token `--alias-menu-max-width` = `min(100vw − --alias-overlay-viewport-gap, 20rem)` (replaces `--alias-dialog-width` in `menu.ts`; TOKENS.md). | `aad9fa8`, `6efdf33` | `review5.test.tsx` fr/en/ar: "Société d'Études Électriques Ouarzazate SARL" and "شركة الأطلس للتجارة والتوزيع" listed in full, wrapped, not truncated, axe on the open menu |
| D3 (Low–Medium, WCAG 2.5.3) the accessible name did not start with the visible text | Company switcher: "AD – Atlas Démo SARL, changer de société" below 640 px (the "AD –" prefix is `sr-only sm:hidden`), "Atlas Démo SARL, changer de société" from 640 px; user menu: "NB – Nadia Berrada, Commercial, menu utilisateur" below 1024 px (prefix `sr-only lg:hidden`), "Nadia Berrada, Commercial, menu utilisateur" from 1024 px; language switcher (`aria-label`): "Français, changer de langue". Each name is one hidden string with its own separators; the visible name/role are `aria-hidden` (they repeat it). New/changed keys fr/en/ar: `initials.prefix`, `company.change`, `language.change`, `userMenu.label` (now with `{{name}}`), `userMenu.labelWithDetail` (Arabic uses "،"). No prefix when a name has no initials. | `6efdf33` | `review5.test.tsx` fr/en/ar: the name at 320/640/768/1024/1440 px is computed from the Tailwind breakpoint classes and equals the expected string; the visible text at each width (monogram only when nothing else shows) starts the name, punctuation-insensitive; axe with `label-content-name-mismatch` enabled; older tests updated to the new names (`medina`, `overlays`, `review3`, `review4`, `t08`, crm `App`, `accounts`) |
| D5 (Low) below 1024 px the user menu name was "Nadia BerradaCommercial Menu utilisateur" | Same fix: one hidden string "Nadia Berrada, Commercial, menu utilisateur" instead of the visible spans re-used as the name. | `6efdf33` | `review5.test.tsx` (with and without a role) |
| L-2 (Low) button-level `title` on the company switcher became the description (name read twice) | Removed; the name span keeps its `title` (hover tooltip from 640 px). | `6efdf33` | `review5.test.tsx`: no `title`, `aria-describedby` or `aria-description` on the button; `review4`/`t08` expectations updated |
| Nit-2 loading slot width jump below 640 px | Loading slot `w-(--alias-shell-header-control-size) justify-center sm:w-auto sm:justify-start` (`data-slot="company-loading"`). | `6efdf33` | `review5.test.tsx` |
| Nit-1 ignored QA scratch files could break `pnpm lint` | Root `eslint.config.js` global ignores gain `**/test-results/**`. | `5042368` | Manual: a deliberately invalid `web/apps/crm/test-results/scratch.ts` → crm `eslint . --max-warnings 0` exit 0; file removed |
| D4 (beyond AA) 200 % text size at 390/320 px makes the header overflow | Not redesigned (lead: document only). See §7.4. | — | — |

### 7.2 Actual results (worktree root, at `5042368`)

| Command | Exit | Output |
|---|---|---|
| `pnpm run format:check` | 0 | "All matched files use Prettier code style!" (first run failed on `eslint.config.js` CRLF from the edit; re-written by Prettier, no content change) |
| `pnpm lint` | 0 | ESLint `--max-warnings 0` in all packages; "i18n completeness: PASS (4 bundle(s), locales fr, en, ar)" |
| `pnpm typecheck` | 0 | `tsc` clean in all packages |
| `pnpm -r --no-bail test` | 0 | **689 passed, 0 failed**: api-client 4 files / 136, eslint-plugin 2 / 116, i18n 4 / 36, ui 17 / 255, crm 7 / 146 |
| `pnpm build` | 0 | Vite build, then "check-dist: PASS (no fixture code or files in dist)" |

### 7.3 Browser evidence (Chromium headless shell, Playwright 1.64.1, scripted; dev server `pnpm dev --port 5191 --strictPort`, stopped afterwards)

- **Accessible names** (`ariaSnapshot` of the header), `multi.company`, `sales.rep`, `no.company` × fr, en, ar × 320 × 200, 320 × 568, 390, 640, 1440 (45 runs): every name as in §7.1 D3 — e.g. fr 390 "AD – Atlas Démo SARL, changer de société" | "Français, changer de langue" | "NB – Nadia Berrada, Commercial, menu utilisateur"; 640 "Atlas Démo SARL, changer de société"; 1440 "Nadia Berrada, Commercial, menu utilisateur"; ar "AD – Atlas Démo SARL، تغيير الشركة", "NB – Nadia Berrada، مندوب مبيعات، قائمة المستخدم". No `title` on the company, language or user buttons. `scrollWidth` equals the viewport width in all 45.
- **axe-core 4.14** (default rules + `label-content-name-mismatch`): 66 runs (header pages above, open user menus at 320 × 200/256, open company menus with long names): **0 serious/critical**; 45 runs with 0 violations, 21 with only moderate `region` (an open portalled menu; pre-existing).
- **D1 reflow**, user menu × `multi.company`, `sales.rep` × fr, en, ar × 320 × 200 and 320 × 256 (12): the menu ends at the viewport bottom (fr 320 × 200: y 60, height 140, scrollHeight 203 > clientHeight 138); keyboard Enter → End focuses "Se déconnecter" / "Sign out" / "تسجيل الخروج" fully in view (153–193 px), Enter signs out (sign-in page shown); mouse wheel over the menu then click on sign-out (hit-tested at its centre) signs out. Company and language menus at 320 × 200 in fr and ar: the last item fully in view, menu bottom ≤ 200.
- **D2 long names** (fake module rewritten in the browser only: "Société d'Études Électriques Ouarzazate SARL", "شركة الأطلس للتجارة والتوزيع") × fr, en, ar × 320, 390, 1440: both names complete, no horizontal overflow, inside the menu and the viewport; the Latin name wraps to 2 lines. Names: "SD – Société d'Études Électriques Ouarzazate SARL, changer de société"; ar "شا – شركة الأطلس للتجارة والتوزيع، تغيير الشركة".
- Not observed in the browser: the Nit-2 loading slot (the shell renders only after `/auth/me`, so the switcher's loading state did not appear with the dev entry); covered by the unit test only.
- Files (agent scratchpad, not in the repo): `C:\Users\Lenovo\AppData\Local\Temp\claude\cfff45ea9c304489\3d4955e0-d8dd-42af-b56f-09a36ad55961\scratchpad\r5\out\r5-browser.txt` (full log), `header-<user>-<fr|ar>-<w>x<h>.png`, `usermenu-<user>-<lang>-320x<200|256>-<keyboard|mouse>.png`, `<company|language>menu-<fr|ar>-320x200.png`, `companymenu-long-<lang>-<320|390|1440>.png`; script `...\scratchpad\r5\check.mjs`.

### 7.4 Limits

- **D4 (known limit, beyond WCAG AA):** with the browser's text size at 200 % (not page zoom) at 390/320 px the header controls overflow the band; page zoom up to 400 % (320 CSS px) reflows correctly. Not redesigned in M1.
- Still **not run against a backend**; the fallback-policy order of the fake follows the lead's reading of the T03 host (`PermissionPolicies.Configure`), not an observed response.
- The `title` of the navigation menu button (an `IconButton`, `title` = its `aria-label`) is unchanged; Chromium does not expose a description equal to the name.
- The user menu at 1024 px+ shows its round monogram after the name; the accessible name starts with the name (the visible label), not with the initials.
- Two companies with the same initials still look alike in the header below 640 px until the menu is opened (unchanged from §6.4); owner approval of the representative pattern is pending.
- The browser checks are scripted runs, not committed Playwright tests (T09).
