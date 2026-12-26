# M1 · T06b handover — Connect HTTP endpoints, audit port, company scope, host composition

- Date: 2026-12-26 · Branch: `m1/06b-connect-api` on `origin/main` 1e810ee. **Committed locally, not pushed.** Agent: `integration`; acceptance tests written first by `qa` (1ff0e50 … 1b25a4e).
- Acceptance: AT-M1-02, 11 and 19 (HTTP part), T04 item 7, F-10, F5, F8, F9, ADR-0014.
- No migration, no model snapshot change, no new package, nothing in `web/`, `.claude/` or `scripts/`. Synthetic data only; no ERP write path.
- **Fix round 1 is at the end of this file** and has the current results. The two failing QA tests of the first round were test defects; QA fixed them (60fcfed).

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
- **Pool.** An HTTP run uses two pooled connections. The limits of fix round 1 keep enough free; `DEV-SETUP.md` §5 lists what a client sees when none is free (500 when the request itself gets none, 503 when the run cannot start).
- If the end of a run cannot be recorded after 3 attempts, the run stays `running` until its lease expires (default 5 min); the next start then marks it interrupted.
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

## Fix round 1 (2026-12-26, branch `m1/06b-fix1` from 3458a16)

Code review CR-1 to CR-3, security review SEC-1 and SEC-2, QA D1 to D3. Commits: bb47f0a (limits, finish retry, summaries of stops), the SEC-2 fix, docs. QA's three commits were cherry-picked as 60fcfed, e95c8f5 and 9ad28f8.

- **Limits (CR-1, SEC-1).** `Connect:SyncRuns:MaxConcurrent` (10) and `MaxConcurrentPerCompany` (5), per host process, without queuing. The slot is taken after sign-in, permission and antiforgery, before any transaction, and is always released. Refusals are 503 `sync-unavailable` with `Retry-After`, the same for both limits; which one was reached is only in the log (event 6101). Starts ending in 404 or 409 use a slot too. A replay of a stored key also needs a slot, so it can answer 503 when none is free.
- **Start-up check.** The host refuses to start unless the company limit is below the host limit and `Maximum Pool Size` is at least 2 × `MaxConcurrent` + 10. The message holds numbers only. The check is skipped without pooling.
- **End of a run (D1).** Recording it is tried 3 times. If that fails, the answer is 201 with the stored record, status `running`, read on the request's own connection. With the default pool timeout of 15 s this can take about 47 s beyond the run.
- **Reasons (CR-2).** A stopped run says whether the maximum duration or the shutdown stopped it.
- **Durations (CR-3).** `Connect:Runtime:MaxRunDuration` defaults to 80 % of `Connect:SyncRuns:MaxDuration`; a configured value that is not shorter refuses the start.
- **Error summaries (SEC-2, D2).** Codes `erp-call-failed`, `database-unavailable` and `internal-error` with fixed texts. The redacted detail is in the log (event 6007). The runtime's own messages are unchanged.

**Proof.** `OneCompanyCannotStarveTheOthers`: pool of 14, one company sends 1 held start and 20 more, a quarter with random ids. Without the limits, an ordinary request gets no answer within 5 s and the test fails; with them it passes. With a single finish attempt, `TheEndOfARunSurvivesAnEmptyPool` fails.

**QA tests that conflict with these changes (5 cases, not edited):**
- `SyncHttpResilienceTests.SimultaneousRunsOnASmallPool` (pools 3, 6, 12) and `AuditReadApiTests.NoPooledConnectionKeepsTheCompanySetting` (pool 4): the start-up check refuses these pools. Six simultaneous starts, two per company, need `MaxConcurrent` 6, `MaxConcurrentPerCompany` 2 and a pool of 22. The audit test can use limits 2 and 1 with a pool of 14.
- `SyncHttpAuditTests.CredentialNeverLeaves`, line 101: expects `[REDACTED]` in `errorSummary`, which no longer holds adapter text. The log still has it.

Two of my own T06a tests pinned the old text and now check the log instead: `SyncRedactionTests`, `SyncSafetyTests`.

| Check | Result |
|---|---|
| `dotnet restore --locked-mode`, `dotnet format --verify-no-changes` | exit 0 each |
| `dotnet build -c Release --no-incremental` | 0 warnings, 0 errors |
| Full `dotnet test` | **exit 2**: 1293 total, 1288 passed, 5 failed (above), 0 skipped; no 10048 errors |
| Semgrep 1.185.0 (67518c174185), `p/csharp` and `.semgrep/alias.yml` | 0 findings, 0 errors, 397 files |

Not tested over HTTP: the summary of a run stopped by a host shutdown (the in-memory server disposes the host without waiting for the request). Not run: `scripts/ci.sh`, gitleaks, Trivy, `pnpm` (no web change).

## Final review results (2026-12-26, code and tests at 9c99ad6)

| Check | Result |
|---|---|
| Code review, round 2 (at 6a7f984) | APPROVE WITH NITS |
| Security review, round 2 (at 6a7f984) | APPROVE |
| QA | PASS WITH NOTES |
| Full `dotnet test --solution AliasBusinessSuite.slnx -c Release` | exit 0: 1296 total, 1296 passed, 0 skipped |
| Release build | 0 warnings, 0 errors |

QA adapted the five cases that pinned the old behaviour (dc536df, 9c99ad6); the failures listed above no longer apply. Commit ids change when the branch is rebased for the PR.

Known behaviour to keep in mind:
- A 201 with status `running` is stored under its idempotency key, so a replay keeps showing `running`. Clients read the current state with `GET /connect/sync-runs/{id}`.
- If the end of a run cannot be recorded and the record cannot be read back either, the answer is 503 although a run exists. A retry gets 409 until the lease expires.
- One user with the permission in two companies can fill all sync slots of a host. Only sync starts are affected. Add a cap per user before a real multi-company deployment.
