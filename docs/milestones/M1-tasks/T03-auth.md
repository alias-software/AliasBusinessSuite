# M1 · T03 — Authentication, sessions, company context and permission policies (Day 3)

- Owner agents: `qa` writes the acceptance tests first (failing), then `backend` implements · Reviewers: `code-reviewer`, `security-reviewer` (+ `qa` verification)
- Branch: `m1/03-auth` (worktree `.claude/worktrees/m1-03`, from `main` @ 212da51) · Started 2026-12-06
- Sources: M1 milestone §1.2, §4, §5, §6 day 3; ADR-0005 (identity, sessions, authorization), ADR-0004 (company scope), ADR-0006 (privileges, host refuses migrator/owner), ADR-0008 (API conventions, problem details); T02-handover.md "Follow-up T03 — MANDATORY"
- Acceptance links: **AT-M1-01, 02, 09, 17, 21**; host-startup part of **AT-M1-18** (refuse migrator/owner and unsafe session settings)

## Scope (in)
1. **API host wiring** in `src/crm/Alias.Crm.Host` (minimal APIs under `/api/v1`), with reusable pieces in `src/core/Alias.Core.AspNetCore` / `Alias.Core.Identity` so other products can reuse them (ADR-0002).
2. **ASP.NET Core Identity** on the existing T02 tables (`core.users` …, no Identity roles; ALIAS roles are `core.roles`). Do **not** set `IdentityOptions.Stores.SchemaVersion` (T02 handover). Password minimum length 12; lockout 5 failures → 15 min.
3. **Endpoints** (ADR-0008 problem details, message keys, no stack traces):
   - `POST /api/v1/auth/login` (anonymous; generic 401 message for unknown user / wrong password / locked / disabled; rate-limited per IP **and** per account), `POST /api/v1/auth/logout` (server-side invalidation via security stamp), `GET /api/v1/auth/me` (user, memberships, permissions per company), `GET /api/v1/auth/antiforgery` (token for the SPA).
   - `POST /api/v1/core/users/{id}/revoke-sessions` (`core.users.manage`, TenantAdmin) — updates the security stamp; writes an audit event through a minimal audit writer in `Alias.Core.Audit` (T04 completes the audit service; keep the interface small and documented).
4. **Cookie session**: `HttpOnly`, `Secure`, `SameSite=Strict`, sliding 8 h, absolute 12 h; no tokens in responses other than the antiforgery request token.
5. **Antiforgery** on every state-changing request (`POST/PUT/PATCH/DELETE`), except login (document why, and keep login rate limits).
6. **Security stamp validated on every request** (interval 0, cached per request). Password change, user disabled, all memberships removed, admin revoke → existing cookie rejected on its next request.
7. **Persistent Data Protection keys** in `core.data_protection_keys`, fixed application name; restart keeps session + antiforgery valid (AT-M1-21). PP-03 (encryption at rest) stays a pre-production gate — note it, do not implement.
8. **Company context middleware**: header `X-Alias-Company` validated against the user's memberships on every request; non-member company → 403 + audited denial (via the minimal audit writer); permissions loaded from the database for the active company per request (request-scoped cache; no cross-request cache in M1). Never trust company or permissions from the cookie or request body.
9. **Authorization**: permission policies (`crm.accounts.read`, `crm.accounts.create`, `connect.sync.run`, `core.audit.read`, `core.users.manage`); fallback policy = authenticated **and** explicit permission; anonymous only where declared (login, health). **Architecture test**: every mapped `/api/v1` endpoint has an authorization policy or an explicit, allow-listed anonymous marker (AT-M1-02).
10. **Host-startup safety assertions (T02 follow-up, MANDATORY)** on the `alias_app` connection: `current_user = 'alias_app'`; `session_replication_role = 'origin'`; `row_security = 'on'`; `search_path` as expected; no `app.*` / `alias.*` value preset; `alias_app` has no UPDATE/DELETE/TRUNCATE on `core.audit_events` (`has_table_privilege`); the connection is not the migrator/owner and not superuser. Refuse to start otherwise (clear log message, non-zero exit), with tests for each condition.
11. **Tests** (real PostgreSQL 18 via the existing Testcontainers fixtures — never mocked or skipped; test names carry the AT ids): AT-M1-01, 02 (integration + architecture), 09, 17 (all five revocation/revalidation cases), 21 (restart = new host instance on the same database), and the startup assertions.
12. Docs: `docs/DEPENDENCIES.md` rows under a "T03" subsection for any new package; handover `docs/milestones/M1-tasks/T03-handover.md` (actual commands and results, deviations, follow-ups).

## Rules
- Package versions exact, **published on or before 2026-11-22** (two-week release age), licences recorded; no paid dependencies.
- **Migrations are owned by T02/`database`.** If a schema change is truly required, stop and report it instead of editing migrations.
- Do not edit `web/**`, `src/connect/**` (parallel T06), `.claude/**`. CI-script changes only if a gate requires it — report first.
- Synthetic data only; no secrets in the repo (passwords from env/user-secrets or generated in tests).
- Small conventional commits on `m1/03-auth`, each ending with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`; push the branch; do not open a PR or merge.
- Done = `bash scripts/ci.sh` and `pwsh -NoProfile -File scripts/ci.ps1` both PASS (19 gates) from the worktree's fresh-clone equivalent, with the new PostgreSQL tests counted.

## Out of scope
Full audit service and audit read API, SaveChanges company guard (T04); CRM accounts API, idempotency (T05); Connect runtime (T06); web login/company switcher (T07b/T08); MFA (PP-02), breached-password check (PP-07), encrypted key ring (PP-03).
