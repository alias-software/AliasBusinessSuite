# M1 · T02 — Database schema, migrations, roles and seeder (Day 2)

- Owner agent: `database` (single owner of migrations in M1) · Reviewers: `code-reviewer`, `security-reviewer`
- Branch: `m1/02-schema` (from `main` @ 1cd28dd) · Started 2026-11-28
- Sources: M1 milestone §3–§6, ADR-0002 (independent module migrations), ADR-0004 (company scope), ADR-0005 (Data Protection keys, identity), ADR-0006 (audit + privileges), ADR-0007 (Connect tables), ADR-0008 (idempotency records)
- Acceptance links: **AT-M1-14** (migrations on empty PostgreSQL 18, no pending model changes, seeder), the **database parts of AT-M1-16** (composite FKs, `company_id` immutability trigger) and **AT-M1-18** (three roles, audit privileges and trigger, host refuses to run as owner — the host check itself is T03/T04)

## Scope (in)
1. **Persistence per module** (ADR-0002): one EF Core `DbContext` per module — `CoreDbContext` (schema `core`), `ConnectDbContext` (schema `connect`), `CrmDbContext` (schema `crm`) — each with its own migrations folder and history table (`core.__ef_migrations_core`, `connect.__ef_migrations_connect`, `crm.__ef_migrations_crm`). Npgsql provider, snake_case naming, `timestamptz` UTC, UUIDv7 ids generated in code.
2. **Tables** (fields only as specified; no business logic — services come in T03–T06):
   - `core`: companies; ASP.NET Core Identity tables (users etc.) in `core`; memberships (user × company); roles; role_permissions; membership_roles; audit_events; data_protection_keys; idempotency_records (company-owned; ADR-0008 scope columns: principal, company, operation, key, request fingerprint, stored status/body, expires_at).
   - `connect`: connections (company-owned, secret **reference** only), external_links (unique `(company_id, connection_id, object_type, external_id)`), sync_runs (status, counters, lease_expires_at; partial unique index on `(connection_id, object_type) WHERE status = 'running'`), sync_watermarks, dead_letters.
   - `crm`: accounts per milestone §3 (ICE `text` nullable with check `ice ~ '^[0-9]{15}$'`, `country_code char(2)` default `MA`, unique `(company_id, code)` where code not null, source enum).
3. **Company isolation in the schema** (ADR-0004): every company-owned table has a unique key `(company_id, id)`; references between company-owned tables use composite FKs `(company_id, x_id) → parent(company_id, id)`; a shared `BEFORE UPDATE` trigger function rejects any change of `company_id`.
4. **Audit** (ADR-0006): `core.audit_events` append-only — trigger rejecting UPDATE/DELETE/TRUNCATE; company-filtered read view for the audit API.
5. **Roles and grants** (ADR-0006): SQL (in migrations or an idempotent role script run by the migrator) creating `alias_migrator` (owner, DDL), `alias_app` (DML on business tables; INSERT on `core.audit_events` + SELECT via the view only; no UPDATE/DELETE/TRUNCATE on audit; not owner; NOBYPASSRLS), `alias_audit_reader` (SELECT on audit). Role passwords are never in the repo: provided by environment/user-secrets at deploy/test time.
6. **Migration bundle**: the CRM host applies Core → Connect → CRM migrations in order (a small migration runner or `dotnet ef` bundle, connected as the migrator).
7. **Tests** in `tests/Alias.Crm.IntegrationTests` (or a new `tests/Alias.Persistence.Tests`) with **Testcontainers PostgreSQL 18** (image pinned by digest): all migrations apply to an empty DB; no pending model changes per context; as `alias_app`: UPDATE/DELETE/TRUNCATE on audit fail, DDL fails; audit trigger blocks UPDATE/DELETE even as migrator; composite FK rejects a child pointing to another company's parent; `company_id` change rejected by the trigger (raw SQL); ICE check constraint; company-scoped uniqueness of account code; partial unique index on running sync runs. Test names carry the AT ids. **Mandatory PostgreSQL tests must really run — never mocked or skipped (owner rule).**
8. **Seeder** `tools/Alias.Seed`: synthetic tenant, companies "Atlas Démo SARL" and "Oasis Démo SA", users per M1 role (TenantAdmin, SalesManager, SalesRep, ReadOnly, plus one user in both companies), the role→permission catalogue, a mock ERP connection per company, a few synthetic accounts. Passwords come from an environment variable or are generated and printed once — **no literal passwords in the repo**. Clearly labelled synthetic; never part of production migrations.
9. **Semgrep F-05**: narrow the raw-SQL allow-list from the whole `src/core/Alias.Core.Companies/Persistence/` directory to the specific reviewed files that need raw SQL (role/trigger DDL), or use per-line reviewed suppressions only if the gate design allows — keep `semgrep --test` green.
10. Docs: `docs/DEPENDENCIES.md` (every new package, exact version, licence — add rows under a "T02" subsection to avoid conflicts with the parallel web task); task handover in `docs/milestones/M1-tasks/T02-handover.md` (the lead merges it into STATUS.md).

## Rules
- Versions exact, **published on or before 2026-11-14**; licences recorded; avoid list respected.
- Local/disposable databases only (Testcontainers; or the local PostgreSQL 18 service on a dedicated `alias_dev_*` database). Never DROP anything you did not create in this task.
- Do not edit `scripts/ci.*`, `.github/**`, `web/**`, `pnpm-*` or `.claude/**` (parallel task T07a owns web and CI-script changes). If you believe a CI change is required, report it.
- Commit on `m1/02-schema` in small conventional commits ending with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`; do not push.
- Done = `bash scripts/ci.sh` and `pwsh scripts/ci.ps1` both PASS (all gates), with the new PostgreSQL tests counted in `dotnet test`.

## Out of scope
Auth endpoints, services, APIs, audit service logic, Connect runtime logic, UI (T03–T08).
