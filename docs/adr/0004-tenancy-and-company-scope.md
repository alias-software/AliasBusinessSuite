# ADR-0004: Tenancy and company scope

- Status: **Accepted** (2026-11-25, product owner — Control Room D-01, with corrections incorporated below)
- Date: 2026-11-25
- Amendment note, 2026-12-29 (records D-32, for M1 only): memberships are exempt from the per-company read query filter of §3. Full coverage comes with PP-01.
- Tags: **[M1]** = implemented and tested in M1 · **[PP-xx]** = mandatory pre-production gate (docs/REVIEW-GATES.md §7)

## Context
ARCHITECTURE.md: "Company/tenant scope enforced server-side on every query; distinguish company from tenant." Products ship both cloud (subscription) and on-prem (licence). Moroccan groups typically run several legal entities (Sage "dossiers"/companies) under one customer.

## Definitions
- **Tenant** = one ALIAS customer organisation. It is the licensing, billing, deployment and data-ownership boundary.
- **Company** = a legal entity inside a tenant (maps to an ERP company/dossier). Business data always belongs to exactly one company.
- **Membership** = a user's access to a company with one or more roles. A user belongs to one tenant and may be a member of several of its companies.

## Options considered
1. **Isolated deployment per tenant** (own database) + `company_id` on every business row. Strongest isolation, same model on-prem and cloud, per-customer restore/export/delete. Cost: more databases to operate in cloud.
2. Shared multi-tenant database with `tenant_id` + `company_id` + RLS. Cheapest at scale; one bug leaks across customers; diverges from on-prem.

## Decision
Option 1. A deployment serves one tenant; the tenant identity is configuration, not a row filter. Inside the tenant, company isolation is enforced at every layer:

1. **[M1] Active company is validated every request.** Selected by header `X-Alias-Company`; checked against the user's current memberships server-side; non-member → 403 + audited denial.
2. **[M1] Single source of truth.** A scoped `ICompanyContext` is the only source of the company id for application code; `company_id` in request bodies is ignored.
3. **[M1] Isolation on all CRUD operations, not only reads.**
   - Reads: EF Core global query filter on every `ICompanyOwned` entity; foreign ids → **404** (no existence leak).
   - Create: `company_id` set from the context.
   - Update/Delete: an EF `SaveChanges` interceptor rejects any Added/Modified/Deleted company-owned entity whose `company_id` differs from the context (throws → 404/403, audited). Applies even when a query filter was bypassed with `IgnoreQueryFilters` (which is itself forbidden outside reviewed infrastructure code by a Semgrep rule).
4. **[M1] Company-scoped foreign keys.** Every company-owned table has a unique key `(company_id, id)`; references between company-owned tables are **composite foreign keys `(company_id, <parent>_id) → parent(company_id, id)`**, so the database itself refuses a row that points to another company's parent.
5. **[M1] Immutable company ownership.** `company_id` cannot change after insert: the EF interceptor rejects modification, and a PostgreSQL `BEFORE UPDATE` trigger raises an error if `company_id` changes (defence in depth for any non-EF path). Moving data between companies is a future explicit, audited operation (copy + archive), not an update.
6. **[M1] Company-scoped uniqueness** (e.g. `(company_id, code)`).
7. **[PP-01] PostgreSQL row-level security is mandatory before any real customer deployment.** Policies on every company-owned table keyed on a per-transaction setting (`SET LOCAL app.company_id`), set by an EF connection/transaction interceptor; runtime role is not the table owner and has no `BYPASSRLS`. May be implemented earlier if M1 time allows; not required to close M1.

## Consequences
- Cloud operations automate per-tenant database provisioning, migration and backup (DevOps backlog).
- Tables keep `company_id` even in single-company tenants.
- If shared multi-tenant cloud is ever required, a new ADR adds `tenant_id`; the company path is already in place.

## Verification
- AT-M1-05/06/07 (reads, cross-company, forged header, membership).
- **AT-M1-16** (new): update/delete of another company's object refused; insert with a child referencing another company's parent fails on the composite FK; `company_id` change rejected by interceptor **and** by the trigger (raw SQL test).
- Architecture test: every `ICompanyOwned` entity has a query filter, a `(company_id, id)` key and composite FKs for company-owned references.
- PP-01 test suite: same cross-company tests pass with EF filters disabled, proving RLS alone blocks access.

## Open questions
- D-07: cloud provider/region (decided after legal review D-12).
