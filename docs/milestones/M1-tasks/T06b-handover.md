# M1 · T06b handover — Connect HTTP endpoints, audit port, company scope, host composition

- Date: 2026-12-26 · Branch: `m1/06b-connect-api` on `origin/main` 1e810ee. **Committed locally, not pushed.** Agent: `integration`; acceptance tests written first by `qa` (1ff0e50 … 1b25a4e).
- Acceptance: AT-M1-02, 11 and 19 (HTTP part), T04 item 7, F-10, F5, F8, F9, ADR-0014.
- No migration, no model snapshot change, no new package, nothing in `web/`, `.claude/` or `scripts/`. Synthetic data only; no ERP write path.
- **Two QA tests fail.** I believe both are test defects; see "Failing tests".

## Commits
- c575b7e rename to `Alias.Connect.Adapters.Mock` (ADR-0014)
- 93c8614 runtime: company-scoped contexts, database timeouts, bound credentials, audit port
- c8f938b seed: bound credential references
- bfb3668 endpoints, host composition, OpenAPI
- 4d2be8c tests: binding rules, pool sizing, client disconnect
- mock sync setup in `docs/runbooks/DEV-SETUP.md` §5, `docs/DEPENDENCIES.md` §7.13
- two `fix(connect)` commits: the start audit row (see "Start audit row")
- this handover

## What was built
1. **Endpoints** (`Alias.Crm.Host/Connect`): `POST /api/v1/connect/sync-runs`, `GET /api/v1/connect/sync-runs/{id}`, `GET /api/v1/connect/connections`. No response carries a credential reference or connection settings.
2. **Bounded run.** The start handler uses its own token (`Connect:SyncRuns:MaxDuration`, default 5 min, plus host shutdown), never `RequestAborted`. At the bound the run ends `interrupted`, with 201.
3. **Database timeouts.** `LockTimeout` 5 s and `StatementTimeout` 30 s on every runner transaction. Before the run row exists: 503 `sync-unavailable` with `Retry-After`, nothing stored. After it: a failed run with 201.
4. **Company scope** (F-10). Runner, CRM port and audit port are scoped per request, with the company guard and filters. No `SetForSystemActor`.
5. **Sync audit** (T04 item 7). Changed records have actor `system:connect`, no actor id, and the run id as correlation id.
6. **Credentials** (F5). Only `env:ALIAS_ERP_<connection id, 32 uppercase hex>_CREDENTIAL` is accepted, checked before a value is read.
7. **Mock adapter** (F9). Registered only in Development, Test or Demo with `Connect:Adapters:Mock:Enabled`. The flag in any other environment refuses the start.
8. **OpenAPI** regenerated; additions only.

## Start audit row (replaces D-38 item 4)
`connect.sync_run.started` is written in the transaction that inserts the run row, through `IAuditWriter.AppendAsync(entry, transaction, ct)`. Both commit together before any ERP call. The runtime does not know the audit action: the host passes a callback, `SyncRunRequest.RecordStart`.

- If the append fails, there is no run and no ERP call: 503 for a database timeout, 500 for anything else. The same key can start a run later.
- Refused starts leave no row. An interrupted run keeps its row, so a host crash can no longer lose it.
- A replay writes no second row. If completing the idempotency record fails after a run, the key is released, and a retry starts a second run with its own row. That is accurate, and the sync itself creates no duplicates.

**The lock conflict behind the change.** At first I wrote the row in the request transaction, before the run. That transaction then held a lock on `core.audit_events` for the whole run:

1. A statement needing the whole table (here `TRUNCATE core.audit_events` in QA's `PrivilegeTests`) waits for the request.
2. The runner's own audit insert queues behind that statement.
3. The request waits for the runner. PostgreSQL cannot see this cycle, so only the 5 s lock timeout ended it, and the run failed.

Evidence: a probe holding a run showed `TRUNCATE core.audit_events <= idle in transaction`, then a failed run with `55P03: canceling statement due to lock timeout`. In two full runs it also failed `SyncForCompanyALeavesCompanyBUnchanged` (twice) and `AChangeDatedBeyondTheToleranceIsDeadLetteredAndNeverMovesTheWatermark` (once). Neither has failed since. The conflict was with a table-wide lock, not with the page transactions alone. `SyncAuditLockTests` covers it, and fails on the first version.

**Rule to keep:** the request transaction must not write to a table the runner writes to.

## Failing tests (QA's, not edited)
1. `CredentialBindingTests.ReferenceOfAnotherConnectionIsRefused(owner: "same company")`, line 64: expected `succeeded`, actual `partial`. All F5 assertions before it pass. The other connection has already synced the same customers into this company, so all 12 records are dead-lettered as `conflict:code` (T06a decision 6). A probe confirmed the reason. Suggested fix: assert that the run is not `failed`, or give the second connection other customer codes.
2. `SyncHttpRunTests.ClientDisconnectDoesNotInterruptTheRun`: times out after 120 s. It awaits the cancelled client call before releasing the held ERP call, but the in-memory server ends that call only when the server has finished. `SyncDisconnectTests` runs the same scenario with the hold released first, and passes. With the handler changed to use `RequestAborted` it fails (`interrupted`), as intended.

## Limits
- **Pool sizing.** An HTTP run uses two pooled connections. `Maximum Pool Size` must be at least twice the simultaneous runs, plus normal traffic. With none free, a start is 503 after the pool `Timeout`; a run already started ends as failed.
- If the database fails while a run is being finished, the run stays `running` until its lease expires (default 5 min); the next start marks it interrupted.
- The mock adapter accepts any credential, hence its gating.
- Databases seeded before T06b hold references that are now refused: seed a new one.
- No rate limit on the sync endpoints (threat model D1).
- ERP field mappings other than the synthetic mock's remain an OPEN DECISION (D-05).

## Follow-ups
- Record the change to D-38 item 4 in the decision log.
- ADR-0002 and ADR-0007 still name `Alias.Connect.Mock`.
- There is no demo runbook or compose file yet, so the mock sync steps are in `DEV-SETUP.md` §5. Move them with T09.
- `AuditFieldChange` rename (T04 proposal) not done: QA's tests use the name.
- Before any scheduler: a limit on dead-letter growth. Before a release: a check that the mock adapter is not shipped.
- `bin/` and `obj/` of the renamed mock project still hold ignored `Alias.Connect.Mock.*` files. Not deleted (guard hook).

## Results (2026-12-26, final code)

| Check | Result |
|---|---|
| `dotnet restore --locked-mode` | exit 0 |
| `dotnet format --verify-no-changes` | exit 0 |
| `dotnet build -c Release --no-incremental` | 0 warnings, 0 errors |
| `dotnet test --solution AliasBusinessSuite.slnx -c Release --no-build` | **exit 2**: 1268 total, 1266 passed, 2 failed (above), 0 skipped; no 10048 errors |
| `pnpm -r --no-bail test` | 694 passed (141, 36, 116, 255, 146); run before the start-audit fixes, which touch no web file |
| Semgrep 1.185.0 (67518c174185), `p/csharp` and `.semgrep/alias.yml`, `--strict --error --disable-nosem` | 0 findings, 0 errors, 394 files |

Not run: `scripts/ci.sh` as a whole, gitleaks, Trivy, the `DEV-SETUP.md` §5 steps by hand, and the code, security and QA reviews.
