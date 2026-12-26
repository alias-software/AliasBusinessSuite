# M1 · T09 — Web app on the real host, Playwright suites, demo setup

- Acceptance: **AT-M1-12**, the Playwright part of **AT-M1-13**, the demo part of **AT-M1-14**.
- Sources: M1 milestone §5 and §8; ADR-0003, 0005, 0009, 0011, 0014; UI-UX.md; PITFALLS.md; STATUS.md backlog.
- Gap found when writing this brief (2026-12-26): the CRM host serves no web files, and the web app has only run against its fake server. T09a closes this first.

## Parts
| Part | Agent | Branch | Needs |
|---|---|---|---|
| **T09a** host serves the web app; image, compose, demo runbook | `backend`, then `devops` | `m1/09a-host-demo` | T06b |
| **T09b** web backlog | `frontend-ui` | `m1/09b-web-backlog` | T05; independent of T09a |
| **T09c** Playwright suites | `qa` | `m1/09c-e2e` | T09a, T09b, D-40 |

## T09a — host and demo
1. The host serves the built SPA (`web/apps/crm/dist`) on the same origin as the API.
   - Only the known static files and the HTML entry page are anonymous. Everything under `/api` keeps the deny-by-default fallback, and an unknown `/api` path never returns the HTML page.
   - Client routes return the entry page. Hashed assets are cached for a long time; the entry page is not cached.
   - Security headers on every response: a CSP without `unsafe-inline` or `unsafe-eval` for scripts, `nosniff`, `frame-ancestors 'none'`, a referrer policy. Source maps are never served.
   - The endpoint list of AT-M1-02 names each new anonymous endpoint explicitly.
   - Without a web build, the host still starts and serves the API.
2. `deploy/compose.demo.yml`: PostgreSQL 18, a one-shot migration and seed step, and the host with environment `Demo` and the mock adapter. Synthetic data only.
   - Image: Linux, non-root, minimal base, health check, pinned by digest; no secret in the image. The container scan runs with the existing Trivy image.
   - Published on `127.0.0.1` only. Secrets are generated locally at first start and git-ignored, never committed or printed in logs. The three database roles stay separate.
   - Mock ERP credentials are bound to the connection ids (T06b); the setup does this without manual SQL.
   - Session cookies are `Secure`. State how the demo meets this on `localhost`; never weaken the cookie.
3. `docs/runbooks/DEMO.md`: from a clean clone to the M1 §8 scenario, with start, stop and reset. `DEV-SETUP.md` §5 points to it.
4. **The demo server is never left running** and never starts by itself (owner instruction). Stop everything after a check.

## T09b — web backlog
1. `<bdi>` or `dir="auto"` for every user-supplied value: company names (menu included), city, toast, drawer title.
2. fr, en and ar translations for `validation.page`, `validation.invalid_characters`, `validation.malformed_body`, `validation.idempotency_key`.
3. The character rules of D-39 in the web form, with the same results as the server. The server stays the authority.
4. The company menu keeps a margin from the screen edge below about 400 px (N5-a).
5. Text at 200 % (T08 D4): no loss of content or function.
6. The T08 nits still open in STATUS.md, when they are small.

No new screen or feature, no new dependency, Vitest tests for each item. Sync screens are not in M1: the demo starts a sync through the API.

## T09c — Playwright
- `tests/e2e`, with `@playwright/test` and `@axe-core/playwright` (listed in ADR-0003 and DEPENDENCIES.md). Exact versions at least 14 days old; browsers pinned.
- Runs against the **real host** with the built SPA and a disposable PostgreSQL, never the fake server. Only the error, offline and loading states may intercept requests.
- AT-M1-12: the full path in fr, en and ar at 1440, 768 and 390 px; the keyboard-only path; axe with 0 serious or critical findings on each screen and on the open drawer and menus.
- AT-M1-13: loading, empty list, error with retry, permission denied (ReadOnly, including the direct route), offline banner.
- A cross-company check through the interface: after switching company, the other company's accounts never appear, including after going back.
- Representative screenshots for the owner's approval, synthetic data only.
- A new CI gate, `e2e`, in `ci.sh`, `ci.ps1` and the workflow (with `devops`). No retries that hide flaky tests. Traces and screenshots are kept only on failure.

## Reviews
Code and security for T09a (static files, headers, image, secrets); code for T09b; T09c is checked in review gate #2 (T10) with everything else.

## Out of scope
HTTPS certificates and real hosting (D-07), Windows service, sync screens, performance baseline beyond the list endpoint (T10).
