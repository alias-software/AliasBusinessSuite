# M1 · T02 handover — database schema, migrations, roles, seeder

- Date: 2026-11-28 · Branch: `m1/02-schema` (not pushed) · Agent: `database`
- Brief: [T02-schema.md](T02-schema.md) · Acceptance: AT-M1-14, database parts of AT-M1-16 and AT-M1-18 (+ DB constraints behind AT-M1-04/10/19)
- Lead merges this into STATUS.md.

## Completed
- **Per-module persistence (ADR-0002).** `CoreDbContext` (`src/core/Alias.Core.AspNetCore/Persistence`, schema `core`, history `core.__ef_migrations_core`), `ConnectDbContext` (`src/connect/Alias.Connect.Runtime/Persistence`, `connect.__ef_migrations_connect`), `CrmDbContext` (`src/crm/Alias.Crm/Persistence`, `crm.__ef_migrations_crm`). Npgsql, snake_case (EFCore.NamingConventions, applied in `OnConfiguring`), `timestamptz` (`DateTimeOffset`, UTC), UUIDv7 ids set in code (`ValueGeneratedNever`). Connect/CRM reference `core.companies` / `core.users` through key-only entities excluded from their migrations.
- **Migrations:** `InitialCore`, `InitialConnect`, `InitialCrm` (dotnet-ef 10.0.15 output + hand-written SQL blocks; LF, no BOM; constant column arrays hoisted to `static readonly` for CA1861 — no analyzer suppressed).
- **Company isolation (ADR-0004):** every company-owned table (9) has `company_id` NOT NULL + FK `core.companies`, unique `(company_id, id)`, composite FKs to company-owned parents, and trigger `core.reject_company_id_change()` (SQLSTATE `AL001`).
- **Audit (ADR-0006):** `core.audit_events` append-only — `core.reject_audit_modification()` (`AL002`) BEFORE UPDATE/DELETE (row) and TRUNCATE (statement); no FKs (a denied request naming an unknown company must still be audited); view `core.company_audit_events` (`security_barrier`) filtered by `app.company_id` (tenant events only with `app.audit_tenant_events = 'on'`). EF maps `AuditEvent` to the table for inserts and to the view for queries.
- **Roles:** `DatabaseRoleProvisioner` + host commands (below). Security-guidance finding (Medium) fixed: attributes re-applied every run, memberships in either direction refused (`AL010`), unexpected ownership refused (`AL011`).
- **Seeder** `tools/Alias.Seed` (also the design-time startup project, so EF Design never ships in the host).
- **Semgrep F-05:** raw-SQL directory allow-list removed (no file needs it).

## Usage (values from environment variables or user-secrets; nothing in the repository)
1. A superuser creates an `alias_dev_*` database, then: `dotnet run --project src/crm/Alias.Crm.Host -- db provision-roles` with `ConnectionStrings__AliasAdmin` (superuser connection to that database) and `AliasDatabase__MigratorPassword`, `AliasDatabase__AppPassword`, `AliasDatabase__AuditReaderPassword` (printable ASCII, ≥ 16 chars). Idempotent.
2. `dotnet run --project src/crm/Alias.Crm.Host -- db migrate` with `ConnectionStrings__AliasMigrator` (user `alias_migrator`). Applies Core → Connect → CRM; refuses any other user.
3. `dotnet run --project tools/Alias.Seed` with `ConnectionStrings__AliasApp` (user `alias_app`) and optionally `ALIAS_SEED_PASSWORD`; without it a password per user is generated and printed once.
4. New migration (database agent only): `dotnet tool restore`, then `dotnet ef migrations add <Name> --project <module project> --startup-project tools/Alias.Seed --context <Context> --output-dir Persistence/Migrations`; normalise to LF/no BOM, run `dotnet format`, hoist constant arrays (CA1861).

## Actual results (2026-11-28, HEAD b943d39, Docker Desktop 29.9.3 already running)
- `bash scripts/ci.sh` → **CI RESULT: PASS (19 gates)**; `pwsh scripts/ci.ps1` → **CI RESULT: PASS (19 gates)**.
- `dotnet test`: **64/64** (Architecture, Core, Crm unit, Crm.IntegrationTests); the integration assembly ran **49** tests = 2 liveness + **47 PostgreSQL tests** in real Testcontainers PostgreSQL 18.6 containers (none skipped or mocked).
- gitleaks: 50 commits + working tree, no leaks. Semgrep: rule tests pass; registry packs 148 loaded / 140 executed, baseline missing/new/modified 0, 0 findings; ALIAS rules (`--disable-nosem`, no raw-SQL allow-list) 0 findings. Trivy: 0 HIGH/CRITICAL (1 MEDIUM = EX-03 minimatch, unchanged); licences clean; SBOM 575 components.
- Negative check: changing one CRM max length without a migration fails the run — the migration bundle itself throws `PendingModelChangesWarning` for `CrmDbContext` (reverted).
- Fixes found by the gates during the task: Prettier flagged `dotnet-tools.json` / `tools/**` (formatted; `tools/` added to `.prettierignore` like `src/` and `tests/`); Semgrep `--strict` partially parsed collection expressions in `SyntheticSeeder.cs` (rewritten with explicit arrays). No gate weakened, no suppression added.

## Tests (display names carry the AT ids; method names have no underscores because CA1707 is an error)
AT-M1-14: host `db provision-roles` + `db migrate` on an empty DB (order, history tables, idempotent rerun); bundle refuses non-migrator; no pending model changes / migrations (core, connect, crm); seeder content + idempotency; seeder refuses non-dev DB and non-app role. AT-M1-16: composite FKs (sync run, external link, membership role); trigger blocks `company_id` change for app and owner; catalog convention check (9 company-owned tables). AT-M1-18: app cannot UPDATE/DELETE/TRUNCATE audit; trigger blocks owner; audit read via filtered view only; audit reader scope; 13 DDL statements denied; role attributes/memberships/ownership; full grant matrix; SCRAM verifiers; provisioning resets elevated roles, fails on memberships (both directions) and on ownership (separate containers). AT-M1-04/10/19 DB constraints: ICE, defaults/checks, code unique per company, one running run, external id per connection.

## Deviations, limitations, follow-ups
- `CoreDbContext` lives in `Alias.Core.AspNetCore/Persistence` (it composes Companies, Identity, Audit and Data Protection; `Alias.Core.Companies` cannot reference Identity). Tenancy helpers stay in `Alias.Core.Companies/Persistence`.
- Identity schema version comes from `IdentityOptions.Stores.SchemaVersion` (the pinning members are internal): T03 must **not** set it, or the model drifts (the no-pending-changes test would catch it). Current tables: users, user_claims, user_logins, user_tokens (no Identity roles; ALIAS roles are `core.roles`).
- "Synthetic tenant" = configuration (ADR-0004), no tenant table; the seeder labels data "ALIAS Démo (synthétique)".
- Role names are cluster-global: two product databases on one PostgreSQL cluster would share `alias_*` roles (deployment ADR/PP-04).
- Provisioning needs a superuser admin connection (resetting SUPERUSER/REPLICATION/BYPASSRLS requires it); managed PostgreSQL without superuser is not covered.
- `sync_runs.triggered_by` has no FK (Connect does not reference Identity). Account `code` uniqueness is case-sensitive as specified. No RLS (PP-01). No upgrade test (no previous release; PP-04).
- The ALIAS raw-SQL rule covers EF `*Raw` APIs only; direct `NpgsqlCommand` text is not covered (all current uses are literals) — consider extending the rule.
- Runtime/SDK: the EF/Identity/DataProtection packages are 10.0.15 because 10.0.12 pulls HIGH-advisory crypto packages; the installed shared runtime 10.0.12 should be checked by devops (docs/DEPENDENCIES.md §7.6).
- Not pushed; reviews by code-reviewer and security-reviewer pending.


## Review round 1 (code-reviewer CHANGES REQUIRED; security-reviewer 0 Critical/High, 3 Medium) — fixes
- **F-1** re-provisioning after `db migrate` failed with AL011 (migrator-owned TOAST tables in `pg_toast`): `pg_toast` allowed; test provision → migrate → provision on the same DB with roles, grants and database ACL unchanged.
- **S-01** `ALTER ROLE … RESET ALL` and `… IN DATABASE … RESET ALL` for the three roles; AL012 if role settings remain, or if the database sets `session_replication_role`, `search_path`, `row_security`, `app.*` or `alias.*`. Test proves a role-level `session_replication_role = replica` applied to `alias_app` before provisioning and is gone after (company_id trigger fires again). The doc comment no longer claims more than the code does.
- **F-2** `pg_advisory_xact_lock` in the provisioner; tests that provision on the shared container run in one non-parallel collection (`SharedProvisioning`).
- **F-3** catalog convention test also reports any FK between two company-owned tables that does not pair `company_id` with `company_id` (negative probe included).
- **F-4** seeder accepts exactly `alias_test` / `alias_test_*`, `alias_dev_*`, `alias_demo_*`.
- **S-05** new migration `RevokeDefaultFunctionExecute` (`ALTER DEFAULT PRIVILEGES FOR ROLE alias_migrator REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC`); committed migrations untouched.
- **S-06** ownership check via `pg_shdepend` (types, large objects, schemas, any other owned object); tests for table, type, large object, schema, migrator-owned type outside module schemas.
- **S-07** `ALIAS_SEED_PASSWORD` must meet the login policy (≥ 12, upper, lower, digit, symbol); the CLI warns not to run it in CI or against shared/production databases.
- **F-5** `IdempotencyRecord.RequestFingerprint` carries a scoped `#pragma warning disable CA1819` (fixed-size SHA-256 mapped to `bytea`; EF needs `byte[]`). It is the only analyzer suppression added by T02.
- **F-6 (accepted, not fixed)** `connect.dead_letters` has composite FKs to its connection and to its run, but the database does not enforce that `dead_letters.connection_id` equals the run's `connection_id` (would need a `(company_id, id, connection_id)` key on `sync_runs`). The Connect runtime (T06) writes both from the same run; revisit if dead letters are ever written outside a run.
- **S-03** threat model §5 notes that `core.company_audit_events` is an app-bug guard only (session settings are spoofable by `alias_app`); DB enforcement with PP-01 RLS or a SECURITY DEFINER function.
- **S-02** DEPENDENCIES §7.6 corrected: the 10.0.15 packages do not protect the host (shared 10.0.12 runtime); runtime update required before Data Protection is configured in T03 — **owner decision D-20**.

## Known limitations (added in review round 1)
- **S-04** `alias_migrator` owns `core.audit_events` and can therefore `ALTER TABLE … DISABLE TRIGGER` and modify audit rows. Mitigations: migrator credentials only at deploy time (never configured on the running host), pgaudit / server-side DDL logging; consider an event trigger or a separate audit-owner role later (PP-06 design).
- **S-08** provisioning sends SCRAM verifiers (never plaintext passwords) as bind parameters; with `log_statement = all` / `log_parameter_max_length` the verifier can appear in server logs. A verifier is not the password but enables offline guessing — keep statement logging off during provisioning and protect server logs.
- **S-09** Data Protection keys in `core.data_protection_keys` are stored in plaintext until **PP-03** (encryption at rest).
