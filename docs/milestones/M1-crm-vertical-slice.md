# M1 — First vertical slice: authenticated, company-scoped CRM accounts with audit

- Status: **Approved 2026-11-25** by the product owner (Control Room D-02), with D-01 architecture corrections incorporated (AT-M1-16…21). Coding starts only after the owner's start signal.
- Dates: Mon 2026-11-30 → Fri 2026-12-11 (10 working days)
- Owner conditions (D-02): synthetic data only; French default with English and Arabic RTL; **no acceptance criterion may be reduced or cut without explicit owner approval**; Docker, PostgreSQL integration tests and security scans must actually run and pass; independent subagents for security, code review and QA; no unresolved Critical/High finding at closure; STATUS.md updated throughout; working application and representative screens presented at the end; no scope expansion (no contacts, leads, opportunities, quotes, dashboards, real Sage, other products).
- Source: START.md ("authenticated company-scoped CRM customer creation and retrieval with audit trail, tests and a demo using synthetic data; mock ERP connector; no other products")
- Architecture: ADR-0002…0009 (Proposed)

## 1. In scope
1. Repository scaffold, toolchain pinning, local CI script with all deterministic gates (docs/REVIEW-GATES.md).
2. **Core (minimum for CRM)**: tenant config, companies, users (ASP.NET Core Identity), company memberships with roles → permissions, cookie login/logout/me, antiforgery, company context, deny-by-default authorization, append-only audit.
3. **CRM**: Account ("customer") create, get by id, list with pagination + name/code search.
4. **Connect**: read-only `IErpCustomerSource`, mock adapter with synthetic fixtures, synchronous sync run with idempotent upsert into CRM accounts, retries, run record, credential redaction.
5. **Web**: app shell, draft ALIAS tokens, login, company switcher, accounts list, create drawer, detail, fr (default) / en / ar-RTL, all required states.
6. Tests at every level + Playwright e2e; synthetic seeder; demo runbook.

## 2. Out of scope (M1)
Contacts, leads, opportunities, pipeline, tasks, quotes, dashboard, CSV, account update/delete endpoints, licensing, notifications, real Sage adapters, cloud deployment, dark theme, any other product.

Deferred but **mandatory before any real customer deployment** (pre-production gates, docs/REVIEW-GATES.md §7): PP-01 RLS, PP-02 admin MFA, PP-03 Data Protection keys encrypted at rest, PP-04 upgrade/restore per product, PP-05 durable jobs + scheduling + DLQ, PP-06 audit retention, PP-07 breached-password check, PP-08 legal/licence review, PP-09 independent human security review + authorized DAST, PP-12 audit integrity, PP-13 secure database provisioning (PP-12/PP-13 and the PP-01 audit-isolation extension: owner decision D-21, 2026-11-29).

## 3. Account fields (D-10 — approved 2026-11-25)
Rules confirmed by the owner: ICE optional, **exactly 15 digits when provided, stored as text (leading zeros preserved)**; default country `MA`; code unique per company when provided; ERP references live in the Connect external-link table (ADR-0007), not on the account; company ownership and created/updated metadata are server-managed. Deferred to later CRM milestones: RC, IF, Patente, detailed addresses, credit limits, payment terms and other commercial fields.
| Field | Type | Rules |
|---|---|---|
| id | UUIDv7 | server-generated |
| company_id | UUID | from company context only |
| name | text | required, 2–200 chars |
| code | text | optional, ≤ 30, kept as typed (NFC), unique per company ignoring case (D-40) |
| ice | text | optional, Moroccan ICE: exactly 15 digits, stored as text |
| email | text | optional, valid email, ≤ 254 |
| phone | text | optional, ≤ 30 |
| city | text | optional, ≤ 100 |
| country_code | char(2) | ISO 3166-1, default `MA` |
| source | enum | `manual` / `erp` |
| created_at/by, updated_at/by | timestamptz / user ref | UTC |
ERP mapping for the mock adapter is defined by our synthetic fixture — it is **not** a Sage mapping.

## 4. API (v1, all under `/api/v1`)
| Method | Path | Permission | Notes |
|---|---|---|---|
| POST | `/auth/login`, `/auth/logout` | anonymous / authenticated | cookie session; rate-limited |
| GET | `/auth/me` | authenticated | user, memberships, permissions per company |
| GET | `/auth/antiforgery` | authenticated | token for SPA |
| POST | `/crm/accounts` | `crm.accounts.create` | `Idempotency-Key` supported; 201 + Location |
| GET | `/crm/accounts/{id}` | `crm.accounts.read` | foreign company → 404 |
| GET | `/crm/accounts?search=&page=&pageSize=` | `crm.accounts.read` | pageSize ≤ 100 |
| POST | `/connect/sync-runs` (`{ "connectionId": "<uuid>", "object": "customers" }`) | `connect.sync.run` | synchronous in M1, lease-protected, returns run record; `Idempotency-Key` supported |
| GET | `/connect/connections` | `connect.sync.run` | lists the company's connections (seeded synthetic mock connection) |
| POST | `/core/users/{id}/revoke-sessions` | `core.users.manage` (TenantAdmin) | updates the security stamp; audited |
| GET | `/connect/sync-runs/{id}` | `connect.sync.run` | |
| GET | `/core/audit-events?objectId=` | `core.audit.read` | for demo/verification |
Active company: header `X-Alias-Company`, validated against memberships every request.

## 5. Acceptance tests (test-first; IDs appear in test names)
| ID | Scenario | Level |
|---|---|---|
| AT-M1-01 | Valid synthetic user logs in → session cookie HttpOnly, Secure, SameSite=Strict; wrong password → 401 with generic message; 5 failures → lockout; logout invalidates session | API integration |
| AT-M1-02 | Every `/api/v1` endpoint except login returns 401 when unauthenticated; architecture test fails if any endpoint lacks an authorization policy | integration + architecture |
| AT-M1-03 | SalesRep in company A creates an account → 201; row has company_id = A, created_by, UTC created_at; response matches OpenAPI | integration |
| AT-M1-04 | Invalid input (missing/short/long name, bad email, ICE not 15 digits, unknown country) → 400 problem details with field paths and message keys | unit + integration |
| AT-M1-05 | Get by id and list in A return only A's accounts; pagination limits enforced (pageSize 101 → 400); search by name/code works | integration |
| AT-M1-06 | **Cross-company**: A-user requesting B's account id → 404; list never contains B rows; multi-company user sees only the active company; header naming a non-member company → 403 + audited denial; company_id in request body is ignored | integration |
| AT-M1-07 | ReadOnly role: create → 403 + audited denial; read → 200 | integration |
| AT-M1-08 | Create writes exactly one audit event (actor, action `crm.account.created`, object, company, UTC time, outcome success, correlation id); denials have outcome `denied`; runtime DB role cannot UPDATE/DELETE audit rows | integration (real PostgreSQL) |
| AT-M1-09 | POST without/with invalid antiforgery token → rejected; no state change, no success audit | integration |
| AT-M1-10 | Same `Idempotency-Key` replayed → same response, one row; duplicate code in same company → 409; same code in another company → allowed | integration |
| AT-M1-11 | Mock sync on a connection: first run creates N accounts; second run creates 0 (N unchanged); changed fixture record → updated + audited as `system:connect`; one transient timeout → retried and succeeds; persistent failure → run `failed` after 3 attempts with no duplicates; logs, run record and errors never contain the mock credential value | integration |
| AT-M1-12 | E2E: login (fr default) → switch company → list → create in drawer → appears → open detail; repeated in en and ar (`dir="rtl"`, mirrored layout); at 1440/768/390; keyboard-only path; axe 0 serious/critical | Playwright |
| AT-M1-13 | UI states: loading skeleton, empty list, API error with retry, permission-denied (ReadOnly sees no create action; direct create route shows permission-denied), offline banner | Playwright + Vitest |
| AT-M1-14 | Migrations apply to empty PostgreSQL 18; no pending model changes; seeder creates synthetic tenant, companies A/B, users per role; demo runbook works from a clean clone | integration + manual demo |
| AT-M1-15 | `scripts/ci.ps1` runs every deterministic gate; results recorded in STATUS.md; no open Critical/High findings | CI |
| AT-M1-16 | **Isolation on every CRUD path** (ADR-0004): update/delete of another company's object refused by the SaveChanges guard; a child row referencing another company's parent fails on the composite FK; changing `company_id` is rejected by the EF guard **and** by the database trigger (raw SQL) | integration (real PostgreSQL) |
| AT-M1-17 | **Session revocation and permission revalidation** (ADR-0005): after password change, user disabled, all memberships removed or admin revoke-sessions, the existing cookie is rejected on its next request; after a role is removed, the permission is denied on the next request without re-login | integration |
| AT-M1-18 | **Privilege separation** (ADR-0006): connected as `alias_app`, UPDATE/DELETE/TRUNCATE on audit and any DDL fail; the audit trigger blocks UPDATE/DELETE even for the migrator; host refuses to start when connected as the migrator/owner; audit API returns only the active company's events and requires `core.audit.read` in that company | integration (real PostgreSQL) |
| AT-M1-19 | **Sync safety** (ADR-0007): concurrent start on the same connection → 409; watermark not advanced when a page fails; records sharing a timestamp across a page boundary are not lost; ALIAS-owned field not overwritten by sync; a run killed mid-way becomes `interrupted` and the next run completes without duplicates; two connections with the same external id create two separate links | integration |
| AT-M1-20 | **Idempotency scoping** (ADR-0008): same key + different body → 422 and no write; same key used by another user, company or operation → independent; concurrent duplicates → exactly one write | integration |
| AT-M1-21 | **Persistent Data Protection keys** (ADR-0005): after a host restart an existing session cookie and antiforgery token remain valid | integration |

## 6. Plan (agent assignment; lead = main session)
| Day | Work | Agent(s) | Review |
|---|---|---|---|
| 1 (Nov 30) | Scaffold: solution + projects per ADR-0002, `global.json`, central packages + lockfiles, pnpm workspace, editorconfig, `scripts/ci.ps1` with format/lint/build/test + gitleaks/semgrep/trivy images, `.gitignore` additions; DEPENDENCIES.md versions | devops | code-reviewer |
| 2 | Core schema + migrations per module: companies, identity, memberships, roles/permissions, audit; **three DB roles** (migrator/app/audit-reader), audit trigger, `company_id` immutability trigger, `(company_id, id)` keys + composite FKs, Data Protection key table; also Connect tables (connections, links, runs, watermarks, dead letters) so migrations stay single-owner; seeder; migration test (AT-14, part of 16/18) | database | code + security |
| 3 | Auth endpoints, cookie/antiforgery, persisted Data Protection keys, security-stamp validation every request, revoke-sessions, per-request permission loading, company context middleware, permission policies, endpoint-policy architecture test (AT-01, 02, 09, 17, 21) | backend (+ qa writes tests first) | — |
| 4 | Audit service, denied-attempt auditing, company-scoped audit read API, privilege tests, SaveChanges company guard (AT-08, 16, 18) | backend | — |
| 5 | CRM accounts API, validation (ICE rules), scoped idempotency with fingerprint, OpenAPI drift check (AT-03…07, 10, 20) → **review gate #1** | backend, qa | code + security + qa |
| 6 | Connect abstractions, mock adapter + connection profile, lease-protected runs, safe watermarks, field ownership, interrupted-run recovery, retries, redaction (AT-11, 19) | integration | security |
| 7 | Web scaffold: tokens draft, ui package, i18n fr/en/ar, app shell, login, company switcher, generated client | frontend-ui | — |
| 8 | Accounts list/create/detail + all states (AT-13) | frontend-ui | — |
| 9 | Playwright suites (AT-12/13), responsive screenshots, compose demo, container scan | qa, devops | performance (list endpoint) |
| 10 (Dec 11) | **Review gate #2** (full), fixes + re-review, STATUS.md handover, demo + representative screens for approval | all reviewers, docs-writer | human |

**Schedule risk (honest view):** the D-01 corrections add roughly 1.5–2 days of work (AT-M1-16…21) to the same 10 days. Work actually started on Fri 27 Nov (3 days early).

**Contingency (D-15, approved 2026-11-27 — applies without further approval):**
- Primary completion target stays **Fri 11 Dec 2026**; progress reviewed on day 5.
- If actual progress requires it, M1 may be extended by **up to two working days, hard stop Tue 15 Dec 2026**. Any extension beyond 15 Dec needs owner approval.
- All 21 acceptance tests remain mandatory; none may be removed or moved to M2 without explicit owner approval. No reduction of security, code-quality or testing requirements. No scope expansion.
- Independent tasks run on parallel subagents where practical.
- Any delay is documented in STATUS.md with its cause and recovery plan.
- The commercial launch target of 30 June 2027 is unchanged.

## 7. Prerequisites
- Docker engine running from day 2 (Testcontainers, scanners). Otherwise integration tests are NOT RUN and M1 cannot close.
- Approval of D-01…D-04 (see GAP-ANALYSIS.md).

## 8. Demo (end of M1)
Clean clone → documented commands → seeded synthetic data (companies "Atlas Démo SARL" and "Oasis Démo SA", fictitious) → log in as each role → create/list accounts → show cross-company denial and audit trail → run mock sync twice → switch to Arabic RTL.
