# M1 · T04 — Audit service, audit read API, SaveChanges company guard (Day 4)

- Owner agents: `qa` writes the acceptance tests first (failing), then `backend` implements. Reviewers: `code-reviewer`, `security-reviewer` (+ `qa` verification). `database` is consulted only if a schema change turns out to be needed (none is expected; see Rules).
- Branch: `m1/04-audit` (worktree `.claude/worktrees/m1-04`). Branch from `main` once T03 has merged. If T03 has not merged when T04 starts, branch from `origin/m1/03-auth` and rebase after the merge; the lead decides.
- Sources:
  - M1 milestone §4 (`GET /core/audit-events`) and §5;
  - ADR-0006 (audit events, privileges, audit access), ADR-0004 §3 (isolation on every CRUD path) and ADR-0008 (problem details, pagination);
  - T03 handover "Follow-ups → T04", T03 security review S-05 and code review H-01;
  - T06a handover §1 (`IConnectAuditPort`) and T06a security review F7;
  - T02 handover (view `core.company_audit_events`, grants, S-03).
- Acceptance links: **AT-M1-08** (all parts except "create writes exactly one event", which T05 completes); **AT-M1-16** (EF guard parts; the database parts are already covered by T02); **AT-M1-18** (audit API part; the privilege and start-up parts are already covered by T02 and T03).

## Dependencies
- T03 merged, or T04 rebased on it: T04 replaces T03's minimal `CoreAuditWriter` and changes T03's denial call sites.
- **Item 7 (`IConnectAuditPort`) needs T06a on `main`.** If T06a has not merged when T04 is otherwise done, item 7 moves to T06b unchanged, and T04 still ships the explicit-transaction writer overload that item 7 uses.
- T05 and T06b depend on T04's writer contract, unit of work and guard. Publish the interfaces in the first commit, so that T05 can start in parallel.

## Scope (in)
1. **Audit service (replaces T03's minimal writer).** Keep `IAuditWriter` in `Alias.Core.Audit` and the implementation in `Alias.Core.AspNetCore/Audit`. Extend `AuditEntry` with `Changes` (structured, not a raw string) and `ClientIp` (filled by the service, never by callers). Writer contract, to be documented on the interface:
   - **Joins the caller's transaction.** `AppendAsync(entry, ct)` joins the transaction open on the request's unit of work (item 2). Without an open transaction it writes in its own short transaction. `AppendAsync(entry, DbTransaction transaction, ct)` joins an explicit transaction and is used by Connect (item 7).
   - **Never flushes unrelated changes.** It writes only its own row, through a short-lived context on the same connection (the H-01 fix). Regression test: a pending tracked change on the request's `CoreDbContext` is not saved by an audit append.
   - **Denials and failures** go through `AppendDenialAsync(entry)`. It always uses its **own connection and transaction** from the data source, so the row persists when the request's transaction rolls back. It uses the `AuditTimeouts.Denial` budget, not `RequestAborted`, and passes through flood control (item 5). Every T03 denial call site moves to this method.
   - Plain INSERT, never read back (`alias_app` has INSERT only). UTC time from the DI `TimeProvider`. The correlation id is the W3C trace id.
2. **Request unit of work (shared connection and transaction).** One `NpgsqlDataSource` per host. `CoreDbContext`, `CrmDbContext` and `ConnectDbContext` resolved in a request scope share **one scoped `DbConnection`**, so that one transaction covers an account insert, its audit row and its idempotency record (T05). Expose a small `IUnitOfWork` (begin/commit/rollback on the shared connection). Contexts get host-built options: naming convention, interceptors (item 6) and this connection. T05 and T06b reuse this.
3. **Redaction of `changes`** (ADR-0006). Callers pass field changes with a classification: `Plain`, `Personal` or `Secret`. The service serialises `{ "<field>": { "before": …, "after": … } }`:
   - `Secret` → always `"[redacted]"`; the value never reaches the row;
   - `Personal` → interim rule in item 8;
   - safety net: any key matching `password|secret|token|credential|apikey|api_key|connectionstring` (case-insensitive) is redacted whatever its classification;
   - size cap 8 KB per row; beyond it, values are dropped and only field names are kept, with `"truncated": true`.

   Unit tests cover each rule.
4. **Client IP (D-12, as far as decided).** ADR-0006 says "stored truncated, final rule with the legal review". Interim rule, configurable, to be confirmed by the owner (open question 2):
   - IPv4 keeps /24 (last octet zeroed); IPv6 keeps /48; an IPv4-mapped IPv6 address is treated as IPv4;
   - the source is `HttpContext.Connection.RemoteIpAddress` only. `X-Forwarded-For` is never read directly; it counts only once forwarded headers with known proxies are configured at deployment (ADR-0011, T03 handover);
   - system actors (`system:connect`) → null.

   The audit API does not return `clientIp` in M1 (data minimisation).
5. **Denial-audit flood control (T03 security S-05).** A partitioned fixed-window limiter (`System.Threading.RateLimiting`, BCL, no package) keyed on (action, actor id, or for anonymous actors the truncated IP, company id):
   - at most **10** denial rows per key per **60 s**;
   - the first suppressed denial in a window writes **one** `core.audit.denials_throttled` row (outcome `denied`, `changes` = `{ "action": … }`) and one warning log line; later ones in that window write nothing;
   - the number of partitions is bounded (for example 10 000). When the bound is reached, a global per-action limiter applies instead, so memory stays bounded;
   - values are configurable; single-host state, documented as such.

   Success rows are never throttled.
6. **SaveChanges company guard (ADR-0004 §3).**
   - Implementation: an EF `SaveChangesInterceptor` in `Alias.Core.Companies/Persistence` (the reviewed tenancy-infrastructure path).
   - It reads the active company from a small `ICompanyScope` abstraction in `Alias.Core.Companies`. The host binds it to `ICompanyContext`; it can be set explicitly for a system actor.
   - For every `ICompanyOwned` entry that is Added, Modified or Deleted, it rejects the save when:
     - there is no scope (fail closed);
     - `CompanyId` is `Guid.Empty`;
     - `CompanyId` differs from the scope;
     - the `CompanyId` property is modified.
   - The rejection throws `CompanyScopeViolationException` before any SQL is sent. The guard never assigns `CompanyId`; services set it from the context.
   - The exception handler maps the exception to **404** `not-found` (no existence leak), plus one denial row `core.company.scope_violation` through `AppendDenialAsync`.
   - The guard is installed on every context built from host options (item 2). The seeder and the migration bundle do not use host options and are unaffected; document this.
   - **Global query filters** on `ICompanyOwned` entities in `CrmDbContext` and `ConnectDbContext`, and on `IdempotencyRecord`: no scope → no rows. `Membership` and `MembershipRole` are read across companies by the T03 company-context resolution by design. They keep the write guard but get no read filter in M1 (open question 4). An architecture test lists every `ICompanyOwned` entity and requires a filter or an entry on that two-item allow-list.
   - Confirm with the migration test that the filters add no pending model change.
7. **`IConnectAuditPort` implementation.**
   - Location: `Alias.Connect.Runtime/Audit/`. Core may not reference Connect (rule `CoreReferencesNoProductOrConnect`); Connect may reference Core.
   - It is an adapter over `IAuditWriter.AppendAsync(entry, transaction, ct)`: actor display `system:connect`, actor id null, company and object from the record, correlation id = the sync run id, and `changes` built with item 3, where email and phone are `Personal`.
   - Replace the T06a test stand-in `RecordingAuditPort` in the integration tests with the real port. The T06a AT-M1-11/19 tests must still pass. If one asserts clear before/after values of a `Personal` field, align it with item 8 and record the change in the handover.
   - The host's DI wiring and the end-to-end `system:connect` check are T06b.
8. **Personal data in audit `changes` (T06a security F7) — interim decision, owner to confirm (open question 1).** Only synthetic data is used in M1.
   - `email` and `phone` are `Personal`: stored as `{ "changed": true }` without values.
   - `name`, `code`, `ice`, `city`, `country_code` and `source` are stored in clear: they identify a legal entity.
   - The final rule, including anonymisation of `changes` and whether a sole trader's name counts as personal data, is set with the legal review (D-12, PP-06, PP-08).
9. **Audit read API** `GET /api/v1/core/audit-events?objectId=&page=&pageSize=`:
   - permission `core.audit.read` **in the active company**: otherwise 403, with the denial audited by the T03 infrastructure;
   - inside one transaction, `SELECT set_config('app.company_id', @company, true)` (parameterised, transaction-local), then a query on `core.company_audit_events`;
   - tenant-level events (no company) are **not** returned in M1. This is stricter than ADR-0006 allows; slips to M2;
   - `objectId` is optional (≤ 100 characters); page and pageSize follow ADR-0008 (pageSize 1–100, otherwise 400 `validation-failed` / `validation.pageSize`);
   - order `occurred_at desc, id desc`;
   - response `{ items: [{ id, occurredAt, actorId, actorDisplay, action, objectType, objectId, outcome, correlationId, changes }], page, pageSize, totalCount }`, where `changes` is a JSON object or null;
   - each read writes one `core.audit.read` success row (object = the `objectId` filter);
   - the endpoint is added to `T03Contract`'s endpoint list (AT-M1-02).
10. **Docs:** `docs/DEPENDENCIES.md` "T04" subsection (expected: no new package) and the handover `docs/milestones/M1-tasks/T04-handover.md` (actual commands and results, deviations, follow-ups for T05/T06b).

## Tests first (`qa`, before implementation; real PostgreSQL 18 via the existing Testcontainers fixtures, never mocked or skipped; AT ids in display names)
QA adds `T04Contract.cs` next to `T03Contract.cs`, with paths, action names, response shape and limits, and writes failing tests for the acceptance criteria below. The backend implements against it; any contract change is agreed with QA and written there.

## Acceptance criteria
- **AT-M1-08:**
  - an audit row carries actor id and display, action, object type and id, company, UTC `occurred_at`, outcome and the W3C correlation id;
  - a write inside a transaction that rolls back leaves no row; one that commits leaves exactly one;
  - an audit append does not save other pending tracked changes (H-01 regression);
  - a denial row persists although the request's transaction rolls back;
  - `changes` redaction and the interim personal-data rule are applied (unit and integration);
  - client IP truncated per item 4, null for `system:connect`; `X-Forwarded-For` is ignored without configured proxies.
- **AT-M1-16 (EF part):**
  - with scope A, an update or delete of a B-owned entity, constructed with B's id and company and attached with `Update`/`Remove` (no `IgnoreQueryFilters`; the Semgrep rule also covers tests), is refused, no SQL is sent, the HTTP result is 404, and one `core.company.scope_violation` denial row exists;
  - an Added entity with an empty or foreign `CompanyId` is refused;
  - a modified `CompanyId` is refused by the guard; the existing T02 trigger test still passes;
  - the guard is present on host-resolved Core, CRM and Connect contexts (DI test);
  - no scope → company-owned writes are refused.
- **AT-M1-18 (API part):**
  - the audit API returns only the active company's events. Seed events in A and B with the same `objectId`; an A user sees only A's;
  - a user without `core.audit.read` in the active company → 403 plus a denial row; a user with it in B but not in A, active company A → 403;
  - after the request, a pooled connection shows `current_setting('app.company_id', true)` empty, which proves `SET LOCAL` scoping;
  - each read writes one `core.audit.read` row;
  - pageSize 101 → 400.
- **S-05:**
  - 50 forbidden requests from one user within 60 s → at most 11 denial rows for that key (10 plus 1 `denials_throttled`);
  - another user is unaffected;
  - after the window, rows resume;
  - success rows are never suppressed.
- **`IConnectAuditPort`** (if T06a is on `main`):
  - a row written in the given transaction has actor `system:connect` and actor id null;
  - after a rollback there is no row;
  - the T06a suite passes with the real port.
- Architecture: every `ICompanyOwned` entity has a query filter or is on the two-item allow-list.
- No existing test weakened; AT-M1-01/02/09/17/21 still pass.

## Rules
- Package versions exact, **published on or before 2026-11-22**, licences recorded; no paid dependencies. None is expected (BCL rate limiting).
- **Migrations are owned by T02/`database`.** The audit columns, view, grants and idempotency table already exist. If a schema change is truly required, stop and report it instead of editing migrations.
- Do not edit `web/**` or `.claude/**`. Edit `src/connect/**` only for item 7, and only after T06a is on `main`. CI-script changes only if a gate requires it; report first.
- Synthetic data only; no secrets in the repository.
- Small conventional commits on `m1/04-audit`, each ending with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Push the branch; do not open a PR or merge.
- **Done** = `bash scripts/ci.sh` and `pwsh -NoProfile -File scripts/ci.ps1` both **PASS (19 gates)** from a fresh clone of the pushed branch, with the new PostgreSQL tests counted.

## Out of scope (and what may slip to M2)
- Accounts API and idempotency (T05); Connect HTTP endpoints and DI wiring (T06b).
- **May slip to M2 (stated here, no AT impact):** tenant-level events in the audit API (TenantAdmin view); a time-based flush of throttle summaries; cross-host flood-control state; filters on `action`, actor or date in the audit API.
- Pre-production, not M1: PP-01 (RLS, including non-spoofable audit scoping, T02 S-03), PP-06 (retention, anonymisation), PP-12 (audit integrity).

## Open questions for the owner
1. **Personal data in `changes` (F7).** The interim rule (item 8) masks email and phone and keeps the other fields in clear.
   - Options: (a) keep the interim rule; (b) also mask `name`; (c) store values and anonymise later (needs a PP-06 design, since rows cannot be updated).
   - Recommendation: (a) for M1, with the final rule at the legal review.
   - Decides: owner, with legal review D-12.
2. **Client-IP truncation (D-12).**
   - Options: (a) IPv4 /24 and IPv6 /48; (b) do not store the IP until the legal review.
   - Recommendation: (a), as ADR-0006 already says "stored truncated".
   - Decides: owner.
3. Tenant-level audit events in the API slip to M2 (stricter than the ADR; no AT impact). Owner acknowledgement only.
4. **Query filter exemption for `Membership` and `MembershipRole`** (ADR-0004 §3 says "every `ICompanyOwned` entity").
   - Options: (a) exempt them from the read filter (they keep the write guard); (b) filter them and move the cross-company membership lookup into allow-listed infrastructure with `IgnoreQueryFilters`, which needs a security review of the Semgrep allow-list.
   - Recommendation: (a) for M1, (b) with PP-01.
   - Decides: owner (a deviation from the wording of an accepted ADR).
