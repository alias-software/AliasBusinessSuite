# M1 · T06b — Alias Connect HTTP endpoints, audit wiring and host composition (after T04/T05)

- Owner agents: `qa` writes the HTTP acceptance tests first (failing), then `integration` implements; `backend` helps with host wiring if asked. Reviewers: `security-reviewer`, `code-reviewer` (+ `qa` verification).
- Branch: `m1/06b-connect-endpoints` (worktree `.claude/worktrees/m1-06b`), branched from `main` once T03, T04, T06a and (for idempotency) T05 have merged. If some have not, branch from the latest of them and rebase after the merges; the lead decides.
- Sources:
  - M1 milestone §4 (`/connect/*`) and §5 AT-M1-11/19;
  - ADR-0007, ADR-0008 (idempotency on sync start), ADR-0004, ADR-0006;
  - **ADR-0014 (Proposed): adapter naming, host composition and mock gating**;
  - T06a handover §5–§6;
  - T06a reviews: code M-2 follow-up (host-supplied context options) and L-5; security F5 (credential binding), F8 (enablement on renewal, timeouts) and F9 (mock never in production);
  - T04 and T05 briefs (writer contract, unit of work, guard, idempotency filter, problem contract).
- Acceptance links: the HTTP parts of **AT-M1-11** and **AT-M1-19** (409 with the active run id, idempotent start, company scoping, `system:connect` audit visible through the API); **AT-M1-02** for the new endpoints.

## Lead decisions (D-38, 2026-12-26; they override the text below where they differ)
1. **Credential binding:** confirmed, `env:ALIAS_ERP_<connection id, 32 uppercase hex>_CREDENTIAL`. The seed and the demo runbook change with it.
2. **Company scope of an HTTP run:** the runner is scoped per request and uses the request's company; `SetForSystemActor` is not used. Record-level audit rows still carry the actor `system:connect`.
3. **Lock or statement timeout before the run row exists:** 503, slug `sync-unavailable`, messageKey `connect.sync.unavailable`, with `Retry-After`. No run is created and the idempotency filter does not store the response. QA adds a test.
4. **`connect.sync_run.started` in the request's unit of work:** accepted as the brief specifies. Known limit: a host crash mid-run loses this row, so the user who started the run is not recorded; the run row and committed pages' audit rows remain. Put it in the handover and to the security reviewer.
5. **Names chosen by QA:** confirmed (`connect.sync_run`, the `Connect:*` configuration keys, `deadLettered` = `records_failed`, `unchanged` = `records_skipped`).
6. **Unpinned details:** a non-UUID `connectionId` gives 400 `validation.malformed_body`, as in T05. The connection list uses the T05 default page size and sorts by display name, then id.
7. **Wire keys are dotted snake_case (D-34)**, for example `connect.sync.already_running`. Validation errors use the list form (D-37).
8. ADR-0014 is accepted (D-30), so item 7 is in scope, including the rename.
9. The branch is `m1/06b-connect-api`. The lead pushes.

## Dependencies
- T03 (policies, company context), T04 (writer, unit of work, guard, `IConnectAuditPort` implementation if it landed there; otherwise it lands here, as T04 item 7), T05 (idempotency endpoint filter, problem helpers, OpenAPI document), T06a merged (runtime, mock, CRM port).
- **ADR-0014 approval is needed for item 7 only** (the host references the renamed mock adapter). Without it, items 1–6 and 8 still ship: the tests register the mock from the test project with `ConfigureTestServices`. The live demo sync waits for the approval.

## Scope (in)
1. **Endpoints** (minimal APIs mapped by `Alias.Crm.Host` under `/api/v1`, policy `connect.sync.run` on all three; company from `ICompanyContext` only, never from the body):
   - `POST /connect/sync-runs`, body `{ "connectionId": "<uuid>", "object": "customers" }`. Antiforgery applies; `Idempotency-Key` is supported through the T05 endpoint filter (operation `connect.sync-runs.start`). The run is synchronous (M1).
     - Result: **201** + `Location: /api/v1/connect/sync-runs/{id}` + the run record. This includes runs that ended `failed`, `partial` or `interrupted`: the run record was created.
     - `SyncRunAlreadyRunning` → **409**, slug `sync-already-running`, messageKey `connect.sync.alreadyRunning`, extension `activeRunId`. The idempotency filter does not store it.
     - `SyncConnectionNotFound` (unknown id or another company's connection) → **404** `not-found`.
     - `SyncConnectionDisabled` → **409** `connection-disabled` / `connect.connection.disabled`.
     - `SyncObjectTypeNotSupported` or a malformed body → **400** `validation-failed`, field `object` / `connectionId` (key `connect.sync.objectUnsupported` or `validation.required`).
     - The run does **not** use `RequestAborted`. It uses a host-bounded token: a maximum run duration (configurable, default 5 min) plus host shutdown. This way, a client disconnect does not interrupt the run and the idempotency record completes.
     - One `connect.sync_run.started` audit row (actor = user, object = run id, company), written in the request's unit-of-work transaction, which commits together with the idempotency record.
     - The run's pages commit in their own transactions (T06a), so the idempotency record is not atomic with them. If finishing the record fails, the key is released, and a retry starts a second run. That is safe, because upserts are idempotent. Document this in the handover.
   - `GET /connect/sync-runs/{id:guid}` → 200 run record; another company's run or an unknown id → 404. Every query filters on the company (T06a M-2).
   - `GET /connect/connections?page=&pageSize=` → `{ items: [{ id, displayName, adapterType, adapterProfile, isEnabled }], page, pageSize, totalCount }`, pageSize ≤ 100 (ADR-0008: no unbounded lists). **Never** expose `secret_reference` or `settings`.
   - Run record JSON: `{ id, connectionId, object, status, startedAt, finishedAt, counters: { read, created, updated, unchanged, deadLettered }, errorSummary }`. `errorSummary` is the already-redacted T06a summary. QA pins the exact names in `T06bContract.cs`, and they are added to `openapi/crm.v1.json`. The drift test must pass.
   - The new slugs and keys go into the OpenAPI enums (T05 item 6b). The web client does not use these endpoints in M1.
2. **Audit wiring.**
   - Register the T04 `IConnectAuditPort` implementation in the host. Its rows are written in the page transaction.
   - Verify end to end: after an HTTP sync, the created and updated accounts' audit rows have actor `system:connect`, actor id null, the active company, and correlation id = run id. Check this both by direct query and through `GET /core/audit-events?objectId=<account id>` as a user with `core.audit.read`.
   - Remove any remaining test stand-in from production wiring.
3. **Host-supplied context options and factory (T06a M-2 follow-up).**
   - Today `SyncRunner` and `CrmAccountUpsertPort` build `ConnectDbContext` and `CrmDbContext` with plain `UseNpgsql(connection)` options, so the T04 company guard and query filters do not apply.
   - Replace this with a host-registered factory, for example `IModuleDbContextFactory<T>.Create(DbConnection, DbTransaction?)`. It builds contexts with the host options: naming convention plus T04 interceptors.
   - Use the single host `NpgsqlDataSource` (`ConnectionStrings:AliasApp`, the connection covered by the start-up safety check).
   - The runner is scoped per request, so the guard's company scope is the request's company. A test asserts that the runner's and the port's contexts carry the guard: a write with a foreign `CompanyId` through the port is refused.
4. **Lease renewal and timeouts (F8).**
   - Each lease renewal (`RenewLeaseAsync`, including the fencing renewal inside the page transaction) also requires `connections.is_enabled` and the same company. If the connection was disabled mid-run, the run stops before the next page and ends `failed` with the value-free summary `connection-disabled`. Pages already committed stay; the watermark stays consistent.
   - Every runtime transaction sets `SET LOCAL lock_timeout` (default 5 s) and `SET LOCAL statement_timeout` (default 30 s). Both are configurable in `ConnectRuntimeOptions`, and options validation requires each to be shorter than the lease duration.
   - A lock or statement timeout is a page failure: the page is rolled back, the watermark is not advanced, and the run ends `failed` or retries per the existing T06a rules.
5. **Credential binding per connection and company (F5).**
   - Required behaviour: a connection can only resolve **its own** credential. Behaviours to check and complete:
     - a reference that another connection, or another company's connection, uses or is bound to is refused before any value is read;
     - the run fails with a configuration error, the ERP is never called, and nothing is logged with the value.
   - Recommended mechanism (lead may choose another with the same tests): the resolver receives `(companyId, connectionId, reference)`, and an `env:` reference must name the connection, `env:ALIAS_ERP_<connectionId:N>_CREDENTIAL`, with the embedded id equal to the connection id.
     - This needs the seeded mock connection's reference and the demo runbook to change. That is seed data in `tools/Alias.Seed`, not a migration; coordinate with `database`.
   - First check what T06a fix round 1 (item F5) already delivered, and only complete the gap.
   - Optional `config:` scheme over user-secrets, keyed by connection id. It may slip to M2.
6. **Tests** (real PostgreSQL 18 via Testcontainers, never mocked or skipped; AT ids in display names; the mock is registered from the test project):
   - AT-M1-11 HTTP:
     - the first `POST` creates N accounts; a second creates 0;
     - a run record by `GET`;
     - a replay with the same `Idempotency-Key` → the same 201 body and no second run;
     - the same key with another body → 422.
   - AT-M1-19 HTTP:
     - while a run holds the lease, `POST` → 409 with `activeRunId` equal to the running run;
     - a concurrent start on the same connection → one 201 and the others 409;
     - another company's connection id → 404;
     - `companyId` in the body is ignored.
   - SalesRep (no `connect.sync.run`) → 403 plus a denial row.
   - Connection list: company-scoped; no secret or settings fields.
   - F8: disabled mid-run → stops before the next page with `connection-disabled`; a statement-timeout case → page rolled back, watermark kept.
   - F5 negative cases.
   - The `system:connect` audit check (item 2).
   - Redaction: the mock credential appears in no HTTP response body or header, run record or log.
7. **Host composition per ADR-0014 (after owner approval):**
   - rename `Alias.Connect.Mock` → `Alias.Connect.Adapters.Mock` (solution, references, lock files, namespaces, `InternalsVisibleTo`, `ExpectedProjects`);
   - architecture rules with explicit project classes that fail closed on an unclassified project, plus synthetic negatives. This replaces `IsAdapter` (L-5);
   - one composition file `Alias.Crm.Host/Composition/ConnectAdapters.cs` registers the mock only in `Development`, `Test` or `Demo` with `Connect:Adapters:Mock:Enabled=true`;
   - start-up refusal when the flag is set in any other environment (F9), with tests: Production with the flag → refuses (message without secrets); Production without the flag → starts without the mock; Demo with the flag → mock registered;
   - demo runbook and compose environment updated.

   If time runs out, the rename may slip to M2. In that case `IsAdapter` becomes an explicit list `{Alias.Connect.Mock}`, the fail-closed classification still applies, and the gating and refusal still ship.
8. **Docs:** handover `docs/milestones/M1-tasks/T06b-handover.md` (actual commands and results, deviations, follow-ups), `docs/DEPENDENCIES.md` "T06b" (expected: no new package).

## Tests first
QA writes `T06bContract.cs` (paths, run-record and connection shapes, status codes, slugs and keys, the idempotency operation name) and the failing tests of item 6 before the endpoints exist. Contract changes are agreed with QA and written there.

## Acceptance criteria
- AT-M1-11 and AT-M1-19 HTTP scenarios of item 6 pass, and all T06a library-level tests still pass.
- AT-M1-02: the three endpoints are in the endpoint list, require `connect.sync.run` and return 401 when unauthenticated. The T05 N-06 guard accepts them (the permission is registered).
- `system:connect` audit verified through the audit API (item 2).
- F5, F8 and M-2 tests pass. F9: gating and refusal tests pass (item 7; the rename part only after ADR-0014 approval).
- The OpenAPI drift test passes with the Connect endpoints in `openapi/crm.v1.json`.
- No existing test weakened.

## Rules
- Package versions exact, **published on or before 2026-11-22**, licences recorded; no paid dependencies. None is expected.
- **Migrations are owned by T02/`database`.** If a schema change is required, stop and report it. The F5 seed change is coordinated with `database`.
- Do not edit `web/**` or `.claude/**`. CI-script changes only if a gate requires it; report first.
- No network calls, no real ERP, no real credentials; synthetic data only.
- Small conventional commits on `m1/06b-connect-endpoints`, each ending with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Push the branch; do not open a PR or merge.
- **Done** = `bash scripts/ci.sh` and `pwsh -NoProfile -File scripts/ci.ps1` both **PASS (19 gates)** from a fresh clone of the pushed branch, with the new PostgreSQL tests counted.

## Out of scope (and what may slip to M2)
- Scheduling, durable jobs, an expired-lease sweep and dead-letter reprocessing (PP-05); real Sage adapters; outbound SSRF defences (first real adapter); an endpoint to link a manual account (T06a §5.6); connection create or update endpoints.
- **May slip to M2 (no AT impact):** the mock project rename (see item 7 fallback); the `config:` credential scheme; asynchronous runs (`202` + polling); the artefact-content check that excludes the mock (proposed pre-production gate in ADR-0014).

## Open questions for the owner
1. **Approve ADR-0014** (host as composition root, adapter naming, mock gating). It amends one sentence of the accepted ADR-0007 and the ADR-0002 rules. **Architecture change: human approval required.**
2. Approve registering the proposed pre-production gate "no mock adapter in production artefacts" (ADR-0014 rule 7).
