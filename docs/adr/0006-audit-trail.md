# ADR-0006: Audit trail and database privileges

- Status: **Accepted** (2026-11-25, product owner — Control Room D-01, with corrections incorporated below)
- Date: 2026-11-25
- Amendment note, 2026-12-29 (fact only, decision unchanged): the test that every state-changing endpoint emits an audit event does not exist yet (review finding G2-06, due in CRM step F1). The audit API returns no tenant-level events in M1.
- Tags: **[M1]** implemented and tested in M1 · **[PP-xx]** pre-production gate

## Context
SECURITY.md: audit actor/action/object/time/company/outcome; separate audit access and retention. CORE.md acceptance: "audit changes".

## Decision

### Audit events
- Table `core.audit_events` (append-only): id (UUIDv7), occurred_at (timestamptz UTC), actor id + display snapshot (or `system:<component>`), company_id (null only for tenant-level events such as login), action (e.g. `crm.account.created`), object_type, object_id, outcome (`success` | `denied` | `failed`), correlation_id, client IP (policy: stored truncated, final rule with legal review D-12), `changes` JSON with field-level before/after, **redacting** secrets and fields marked sensitive.
- **[M1]** Successful changes: audit row in the **same transaction** as the change.
- **[M1]** Denied/failed attempts: separate transaction so they persist when the request fails.
- Explicit audit calls in application services (clear action names, no accidental PII capture) + a test that every state-changing endpoint emits an audit event.

### Separate privileges (three database roles per product database) — [M1]
| Role | Used by | Privileges |
|---|---|---|
| `alias_migrator` | migration bundle only (deploy time) | owns schemas and tables; DDL; never used by the running app |
| `alias_app` | the running product host | DML on business tables; on `core.audit_events` **INSERT only** (+ SELECT through a company-filtered view for the audit API); no UPDATE/DELETE/TRUNCATE on audit; not table owner; no `BYPASSRLS` |
| `alias_audit_reader` | audit export / support tooling | SELECT on audit only |
- Connection strings for each role are separate secrets. The app fails to start if it detects it is connected as the table owner/migrator.
- **[M1] Runtime modification is prevented twice**: by privileges, and by a `BEFORE UPDATE OR DELETE OR TRUNCATE` trigger on `core.audit_events` that raises an error (defence against a future privilege mistake).

### Audit access — [M1]
- The audit read API requires `core.audit.read` **for the active company** and returns only that company's events (company filter + membership check, same as business data). Tenant-level events (no company) are visible only to `TenantAdmin`.
- Audit reads are themselves audited (`core.audit.read`).

### Retention — [PP-06]
- Retention periods and the purge job (run as a dedicated maintenance role, logged) are defined with the legal review (Law 09-08, D-12) before customer deployment. Data-subject deletion must cover the `changes` content (anonymisation).

## Consequences
Three credentials per product database; deployment scripts create the roles. Restore procedures must restore role grants.

## Verification
- AT-M1-08 (event content, denied outcome).
- **AT-M1-18** (new): as `alias_app`, UPDATE/DELETE/TRUNCATE on audit fail; the trigger blocks them even when privileges are temporarily granted (test as migrator); `alias_app` cannot run DDL; audit API returns only the active company's events and refuses users without `core.audit.read` in that company.
