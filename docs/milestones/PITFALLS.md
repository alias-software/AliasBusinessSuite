# Implementation and review pitfalls (lessons from M1)

Every implementer and reviewer reads this before starting a task (D-35, 2026-12-26). Each item caused at least one extra review round in M1. Check them before handing over; reviewers check them first.

## Company isolation (multi-tenant)
- Company-owned entities implement `ICompanyOwned` and are configured with `IsCompanyOwned()` (composite key, foreign key to the company, `CompanyId` as a concurrency token) **and** `HasCompanyQueryFilter()` (read filter). Both calls are needed. Never bypass them.
- Resolve DbContexts from DI (host-built options). Never `new XxxDbContext(...)` in a request or sync path: such contexts are unfiltered and unguarded. The allow-list is the seeder, the migration bundle, design-time factories and `CoreAuditWriter`.
- Set `CompanyId` only from the validated `ICompanyContext`, never from the request body or headers.
- Never `Attach`/`Update`/`Remove` a stub built from route values; load through a filtered query first.
- No `IgnoreQueryFilters`, `ExecuteUpdate`/`ExecuteDelete` or raw SQL in request paths without a lead decision. Only exception so far: the two constant commands in `AccountLookups` (2026-12-27); not a precedent.
- Look up one account by code or id through `AccountLookups`, never with a plain equality: for a company missing from the statistics PostgreSQL may read the whole company. Check other tables that get several indexes starting with `company_id`.
- Cross-company access answers 404 (not 403). A refused write adds one `core.company.scope_violation` denial. A read cannot tell a foreign id from an unknown one (query filter), so it writes no denial.

## Audit
- Writes go through `IUnitOfWork`: begin → change → `IAuditWriter.AppendAsync` → idempotency record → commit.
- Denials go through `AppendDenialAsync` (own connection, survives rollback, flood-controlled).
- Classify every `AuditFieldChange`: `Secret` for credentials and tokens, `Personal` for email/phone and other personal data, `Plain` otherwise. The name-based safety nets are a backstop, not the rule.
- Never put foreign-company ids, secrets or full client IPs in audit rows or logs.
- Log route patterns, not raw request paths (log forging).

## API conventions (ADR-0008, D-34)
- Wire `messageKey`s are dotted snake_case (`validation.page_size`, `crm.accounts.code_duplicate`). Client translation keys stay camelCase.
- Validation failures: 400 `validation-failed` with the list form `errors: [{ field, messageKey, params? }]` (settled in T05).
- Count lengths in Unicode code points where the database does (`varchar(n)`); truncate on rune boundaries, never splitting a surrogate pair.
- Refuse control and format characters (Cc/Cf, U+2028/U+2029) in identifiers and filters.

## Code that CI scanners reject
- Semgrep 1.185 (`--strict`) cannot parse, and fails the build on:
  - class primary constructors (`class Foo(int x)`);
  - a trailing comma in a `with { }` expression or object initializer (especially after a collection expression);
  - nested index initializers (`{ [k] = new[] { v } }`).

  Use explicit fields and constructors, and build dictionaries in statements.
- gitleaks scans the history of **every pushed branch**. Never commit credential-like literals, even synthetic ones (`password = "..."`, `"valeur-secrete-..."`). Build test secrets at runtime (fixed prefix plus a random tail).
- No new packages without a DEPENDENCIES.md row and the 14-day age rule. After a rebase that crosses package bumps, refresh `packages.lock.json` (`dotnet restore --force-evaluate`) and keep only the real changes.

## Tests
- Acceptance tests are written first by `qa`. Implementers never weaken them; if one conflicts with an approved design, report it and the lead decides with QA.
- Time-dependent tests: use `TimeProvider`, or windows of 2 s or more with an elapsed-time "inconclusive" guard. No sub-second wall-clock assumptions.
- Integration tests run against Testcontainers PostgreSQL; Docker must be up. Each reviewer and QA works in **its own worktree** (shared worktrees caused locked binaries and contaminated runs).
- Do not run several full integration suites at once on one Windows machine: they exhaust local ports (SocketException 10048) and fail at random. Run one at a time, and always keep the names and messages of failing tests.
- A test that expects the host to **refuse to start** uses `CrmHost.StartRefusalAsync()`, never `Services`, `Server` or `NewClient()`: `WebApplicationFactory` can lose the real reason (`ObjectDisposedException`; CI of #32).
- A test of a **query plan** uses its own database, thousands of rows, `ANALYZE` and default planner settings. On the shared, nearly empty table two indexes cost the same and the choice is random (CI of #33).

## Process
- Reviewers classify findings: **must-fix** (Critical, High, Medium, and acceptance-test gaps) or **follow-up** (Low, Info, Nit). Only must-fix findings trigger a fix round; follow-ups go to the backlog.
- Re-reviews check the must-fix items and run a regression check. They do not re-audit everything.
- Automated scan (plugin) findings go to the lead for triage; implementers do not redesign on them.
- Implementers never push or merge unless the lead says so. The owner merges, with auto-merge when green.

## Pull requests
- **After the owner enables auto-merge on a pull request, no agent pushes to its branch**: the new commit would merge as soon as CI is green, without the owner seeing it. If a change is needed, the owner disables auto-merge first and enables it again after looking.
