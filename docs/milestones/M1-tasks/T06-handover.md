# M1 · T06a handover — Connect runtime core and mock adapter

- Dates: 2026-12-06 to 2026-12-07 (paused once by the usage guard, then resumed). Branch `m1/06-connect` (worktree `.claude/worktrees/m1-06`, base `212da51`). Agent: `integration`.
- Brief: [T06-connect.md](T06-connect.md). Acceptance: **AT-M1-11** and **AT-M1-19** at runtime/library level, on real PostgreSQL 18.
- The HTTP layer is T06b (see §6). The lead merges this file into STATUS.md.
- Reviews pending: `security-reviewer`, `code-reviewer`, `qa`.

## 1. Scope items

| # | Brief item | Status | Commit |
|---|---|---|---|
| 1 | Abstractions | done | `ca174ea` |
| 2 | Mock adapter | done | `abd0804` |
| 3 | Runtime | done | `abd0804` (primitives), `b3dad59` (runner) |
| 4 | CRM upsert port | done | `b3dad59` |
| 5 | Tests on real PostgreSQL | done | `abd0804`, `b3dad59` |
| 5 | Architecture test | done | `7d8339e` |
| 6 | Docs: DEPENDENCIES §7.9 and this handover | done | docs commit on top of `7d8339e` |

**1. Abstractions (`Alias.Connect.Abstractions`)**
- `IErpCustomerSource`: read-only, no write interface. It pages records changed at or after a watermark, strictly after an (change timestamp, external id) cursor, in that order.
- `ErpConnectionProfile`: adapter type, version profile, non-secret settings, credential **reference**, and a `FieldMapping` list with `FieldOwner` Erp/Alias.
- `IErpAdapter` and `ErpCredential`. `ErpCredential.ToString()` always returns `[REDACTED]`.
- `ICredentialResolver`.
- `IAccountUpsertPort`: joins the runtime's page `DbTransaction`.
- `IConnectAuditPort`: actor `system:connect`.

**2. Mock adapter (`Alias.Connect.Mock`)**
- Only `MockErpAdapter` is public (type `mock`, profile `mock-v1`). Its mapping is synthetic, not Sage.
- The internal `MockErp` holds 12 clearly fictitious customers. C0005–C0007 share one change timestamp.
- It checks an expected credential.
- Fault injection: timeout, hang that ignores cancellation, persistent transient unavailability, held calls, credential leaked into a record field, wrong credential.
- Its error messages echo the credential on purpose, so the redaction tests are not vacuous.

**3. Runtime (`Alias.Connect.Runtime`)**
- `SyncRunner` start:
  - Lease-protected. An expired `running` run is marked `interrupted`.
  - A valid lease returns `SyncRunAlreadyRunning(activeRunId)`.
  - Concurrent starts are settled by `ux_sync_runs_one_running_per_connection_object`.
- `SyncRunner` pages:
  - Reads at or after the watermark timestamp (overlap).
  - One transaction per page, in this order: lease fencing, CRM upserts (with audit), external links, dead letters, run counters, watermark.
  - The next run relies on idempotent upsert.
- Calls (`ErpCallPolicy`):
  - Timeout on every call, also enforced with `WaitAsync` for adapters that ignore cancellation.
  - 3 attempts with exponential backoff and jitter, for timeouts and `ErpTransientException` only.
  - Other errors fail at once. Caller cancellation is never retried.
- Redaction (`CredentialRedactor`): removes the raw, URL-encoded and Base64 forms, and redacts before truncating.
- Credential references (`CredentialResolver`): `env:` accepts only variables named `ALIAS_…ERP…`, so `ALIAS_SEED_PASSWORD`, `PATH` and connection strings are refused. Hosts and tests can add more schemes.
- `ConnectionSettings`: a `fieldOwnership` override in the connection's settings JSON.
- Poison records and records carrying the credential go to `connect.dead_letters`. `connection_id` and `sync_run_id` are both taken from the same run (T02 review F-6).
- Run record: `running|succeeded|failed|partial|interrupted`, counters persisted with each page, UTC times, error summary redacted and truncated to 2000 characters.

**4. CRM upsert port (`Alias.Crm.Connect.CrmAccountUpsertPort`)**
- Every query filters on the request's company.
- Accounts get `source = erp`, server-managed times and no user.
- Validation follows D-10 (M1 §3), plus a per-company code-conflict check. It returns value-free reason codes such as `invalid:ice:format` or `conflict:code`.
- ALIAS-owned fields are never overwritten.
- ERP-owned changes (including a local edit) are overwritten and audited with before/after, as `crm.account.created` / `crm.account.updated` by `system:connect`, in the same transaction.
- An account is updated only if a link exists. Manual accounts are therefore never touched unless explicitly linked.

**5. Tests**
- Real PostgreSQL 18.6 via the existing `PostgresFixture` (Testcontainers), runtime role `alias_app`. Never mocked or skipped.
- Mapping to AT ids is in §3.

**Architecture test**
- `ConnectRuntimeReferencesNoAdapter`: Connect abstractions and runtime never reference an adapter.
- `ProductsReferenceNoAdapter`: `Alias.Crm*` never references an adapter.
- Both come with a synthetic negative test.
- `MockAdapterPublicSurfaceIsItsEntryPointOnly` checks that the mock's exported types are `AssemblyMarker` and `MockErpAdapter` only.

**Schema and scope**
- No schema change; existing T02 tables only.
- Not edited: `src/core/**`, `src/crm/Alias.Crm.Host/**`, `web/**`, `.claude/**`, `scripts/**`.

## 2. Actual results

Local runs in the worktree, Windows 11, Docker Desktop 29.9.3, .NET SDK 10.0.404:

| Command | Result |
|---|---|
| `dotnet build AliasBusinessSuite.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | clean |
| `dotnet test --solution AliasBusinessSuite.slnx -c Release --no-build` | **total 193, failed 0, succeeded 193, skipped 0** |

- Before this task the solution had 128 tests. T06a adds 65: 39 in `Alias.Connect.Tests`, 23 Connect integration tests, and 3 architecture cases (2 rule cases and 1 negative test).
- `Alias.Crm.IntegrationTests` ran in 2 m 43 s against a real PostgreSQL 18.6 container.
- The first integration run was 22/23. The one failure was a wrong expected city in a test (C0008's fixture city is Rabat); the test was fixed, not the code.

CI from a fresh clone of the pushed branch: see §7.

## 3. Tests and their AT ids

Method names have no underscores (CA1707). Display names carry the AT id.

**AT-M1-11, integration** (`tests/Alias.Crm.IntegrationTests/Connect/`)
- `SyncRunTests`:
  - first run creates every fixture account and a second run creates none
  - created accounts are audited as system connect in the same company
  - changed fixture record is updated and audited with before and after
  - one transient timeout is retried and the run succeeds
  - non cooperative timeout is enforced and retried
  - persistent failure fails the run after three attempts with no duplicates (then recovers)
  - persistent failure on the first run creates nothing
  - wrong credential fails the run at once without retry
  - unresolvable credential reference fails the run without calling the ERP
- `SyncRedactionTests`: mock credential never appears in logs, run records, errors or dead letters. It checks every company row in sync_runs, dead_letters, external_links, sync_watermarks, connections, crm.accounts and core.audit_events, plus the error summary, dead-letter reason and payload, and all captured log text. Both the raw and URL-encoded forms are checked. It also confirms the credential was really used and the failures were really logged.

**AT-M1-11, unit** (`tests/Alias.Connect.Tests`)
- Redactor removes the credential in raw, URL-encoded and Base64 forms; redactor truncates after redacting.
- Credential object never formats its value.
- Environment credential references are limited to ALIAS ERP variables (8 cases); credential is read from an allowed environment variable; additional schemes resolve through their lookup.
- Retry and timeout:
  - transient error retried
  - persistent transient failure stops after three attempts
  - non-transient error not retried
  - timeout enforced even when the adapter ignores cancellation
  - cooperative timeout retried
  - caller cancellation not retried
- Backoff exponential with bounded jitter; options reject unbounded retries and a lease shorter than a call.
- Mock adapter: rejects a wrong credential; faults simulate timeout and unavailability; synthetic fixture is fictitious and maps every account field; public surface is the entry point only.

**AT-M1-19, integration** (`SyncSafetyTests`)
- start while a run holds the lease returns already running with the active run id
- concurrent starts (8) yield one run and already-running for the others
- watermark is not advanced when a page read fails
- a page that fails while being applied is rolled back as a whole (upserts, audit and links of that page) and the watermark stays
- records sharing a timestamp across a page boundary are not lost
- a run failing inside a shared timestamp loses nothing on resume
- alias owned field is not overwritten by sync
- erp owned field edited locally is overwritten by the erp value and audited
- manual account is never overwritten unless explicitly linked
- killed run becomes interrupted and the next run completes without duplicates (the stale worker, once released, is fenced and writes nothing)
- two connections with the same external id create two separate links
- poison record goes to dead letters of the same run and connection, and the watermark advances (F-6)
- a connection of another company, or a disabled connection, cannot be synced

**AT-M1-19, unit**
- Mock source pages by change timestamp then external id; reads from the watermark inclusively.
- Change marker round-trips in UTC; fits the column even for a long external id; an unreadable marker is rejected.
- Settings override field ownership; invalid settings are rejected (5 cases); empty settings are allowed.

**Architecture**
- `SourceProjectsRespectDependencyRule(ConnectRuntimeReferencesNoAdapter)`
- `SourceProjectsRespectDependencyRule(ProductsReferenceNoAdapter)`
- `AdapterRulesDetectAHostOrRuntimeReferencingTheMockAdapter`

Not testable without HTTP (T06b): the 409 status code itself. At runtime level it is the typed `SyncRunAlreadyRunning` result.

## 4. Deviations

- **No new package** (DEPENDENCIES §7.9). Logging uses `Microsoft.Extensions.Logging.Abstractions`, which already resolves transitively through EF Core, with `LoggerMessage.Define`. A central `PackageVersion` was tried and reverted because it rewrote lock files under `src/core/**`.
- **Naming.** A permission rule blocks file paths containing "Secrets", so the folder and types are named `Credentials` / `ICredentialResolver` / `CredentialResolver`. The T02 column `connect.connections.secret_reference` is unchanged.
- **Test access to internals.** `Alias.Connect.Mock` and `Alias.Connect.Runtime` grant `InternalsVisibleTo` to `Alias.Connect.Tests` and `Alias.Crm.IntegrationTests`. The integration test project now references `Alias.Connect.Mock`. Test projects are outside the product dependency rules.
- **Audit stand-in.** The audit port is implemented in the tests only (`RecordingAuditPort`). It writes `core.audit_events` on the page transaction. The real implementation is T04.
- **Field mapping source.** The mapping comes from the adapter's version profile (`mock-v1`); a connection may override only ownership. No mapping is stored in a table, since the schema has none.

## 5. Decisions for the owner (interpretations made; not Sage mappings)

1. **ALIAS-owned fields on creation.** When sync *creates* an account, ALIAS-owned fields take the ERP value. There is nothing to overwrite yet; afterwards they are never overwritten. The alternative is to leave them empty on create.
2. **Normalisation of ERP values.** Values are trimmed, blanks become null, the country code is upper-cased, and a missing or null country becomes `MA` (D-10 default).
3. **Credential inside a record.** An ERP record that contains the connection credential is dead-lettered (`credential-in-record`) with a redacted payload, and is never stored in CRM.
4. **Caller cancellation.** It marks the run `interrupted`; the next run resumes from the watermark.
5. **Logging.** Logs receive redacted text only, never exception objects, so stack traces are not logged for sync failures.
6. **Code conflict with a manual account.** It is a dead letter (`conflict:code`); the manual account is untouched. Linking is an explicit administrator action (tested by inserting the link directly). No API exists for it yet.
7. **Lease clock.** Leases use the host clock (`TimeProvider`). Clock skew between several hosts is not handled (single-host M1).
8. **Interim validation.** The D-10 validation inside the CRM port duplicates what T05 will build for the API. Merge them in T05.

## 6. Follow-ups

**T06b**
- HTTP endpoints `POST /connect/sync-runs`, `GET /connect/sync-runs/{id}` and `GET /connect/connections` (permission `connect.sync.run`, company from `ICompanyContext`).
- `Idempotency-Key` on sync start (ADR-0008, scoped idempotency records).
- **409 mapping** of `SyncRunAlreadyRunning` with the active run id. 404 for `SyncConnectionNotFound`; a status for disabled connections and unsupported object types.
- Audit of the user's sync-start request.
- **Wire `IConnectAuditPort` to the T04 audit service**, in the same transaction, replacing the test stand-in.
- **Host composition of the mock adapter.** `ProductsReferenceNoAdapter` forbids `Alias.Crm.Host` → `Alias.Connect.Mock`. T06b needs an architect/owner decision: an approved composition-root exception limited to `MockErpAdapter`, or adapter registration through the runtime or configuration.
- A `config:` credential scheme over user-secrets in the host. The seeded reference `env:ALIAS_MOCK_ERP_CREDENTIAL` already passes the `env:` allow-list.

**First real adapter (January)**
- SSRF and outbound defences: an endpoint allow-list per connection, TLS except an explicitly configured local sandbox, no redirects to non-allow-listed hosts, and blocking of link-local, metadata and private ranges.
- Redaction of adapter-specific credential encodings beyond raw, URL and Base64.

**PP-05**
- Durable scheduled execution, a sweep for expired leases, and dead-letter reprocessing.

## 7. CI from a fresh clone

Fresh clone of `origin/m1/06-connect` at **`05419bd`** (scratchpad `t06-ci`, not a worktree), Docker Desktop 29.9.3, 2026-12-07:

- `bash scripts/ci.sh` → **CI RESULT: PASS (19 gates)**, exit 0. Its `dotnet test -c Release`: total 193, failed 0, skipped 0.
- `pwsh -NoProfile -File scripts/ci.ps1` (same clone, run after the bash script) → **CI RESULT: PASS (19 gates)**, exit 0. Its `dotnet test -c Release`: total 193, failed 0, skipped 0. Trivy: 0 HIGH/CRITICAL outside EX-04; SBOM 733 components.
- Only warning: EX-04 (cross-spawn, ESLint tooling) expires 2026-12-14.

Earlier run on `4771c19`: FAIL, 3 of 19 gates.
- `semgrep scan (registry packs)` failed under `--strict` because two C# files were only partly parsed (`MockErp.cs`: `{ [field] = value }`, where `field` is a C# 14 contextual keyword; `SyncSafetyTests.cs`: an indexer initializer). Fixed in `05419bd` by rewriting them as plain statements, with no behaviour change. The registry C# pack then reported 0 results and 0 errors over `src`, `tests` and `tools`.
- `trivy vulnerabilities` failed on a network reset while downloading the vulnerability DB (environmental); `sbom` failed only as a consequence.

No gate was weakened and no suppression was added.

## 8. Review round 1 (security, code, QA) — fixes

QA's two tests (`SyncIsolationAndFencingQaTests`, `6bcfbff`) were pulled first and not edited.

| Item | Fix | Commit | Tests |
|---|---|---|---|
| M-1 / F1 | C0 control characters (except tab, CR, LF) and DEL in the external id, a field key or a value → dead letter `invalid:control-character`; they are replaced by U+FFFD in the dead-letter external id and payload. A per-record PostgreSQL error of class 22/23 raised by the CRM port becomes `database:<sqlstate>`: the record is rolled back to its savepoint and dead-lettered, the page commits. | `6cf941c` | NUL in a name or an external id (integration); 23505 savepoint rollback (QA L2, `1cce5db`) |
| F3 | Dead-letter payload keys that collide after redaction, cleaning or truncation get a `#n` suffix. | `6cf941c` | key collision (integration) |
| F2 | `FutureChangeTolerance` (default 5 min, 0–1 h): a record stamped after now + tolerance (`TimeProvider`) → dead letter `invalid:changed-at:future`; the watermark stops at the last accepted record and never moves past now + tolerance. Such a record is dead-lettered again on every run until its time comes. | `e16fd7e` | future change (integration) |
| F4 | `MaxRecordsPerRun` (10 000, ≥ page size, ≤ 1 000 000) and `MaxRunDuration` (30 min, ≤ 24 h): the run stops at a page boundary, **only once its watermark has passed the starting timestamp** (resume re-reads that timestamp, so stopping earlier could repeat the same page forever); the summary says so. `MaxFieldsPerRecord` (200, ≤ 10 000) → `invalid:too-many-fields`. `MaxDeadLetterPayloadLength` (65 536 chars, 4 096–1 048 576): above it, a minimal payload `{externalId, changedAt, fieldCount, truncated}`. All validated. | `e16fd7e` | record limit, same-timestamp group larger than the limit, duration limit, too many fields, oversized payload (integration); option bounds (unit) |
| M-2 | The four `sync_runs` queries (running check, lease renewal ×2, finish, snapshot) filter on the run's company. | `8d81991` | existing suite |
| L-3 / F10 | Minimum credential length 8 (`SyncRunner.MinimumCredentialLength`): shorter → configuration error naming the length, not the value; the ERP is not called. | `8d81991` | short credential (integration) |
| F5 | `\z` anchor in the `env:` allow-list regex (a trailing newline is refused). | `8d81991` | allow-list theory + direct case (unit) |
| N-1 | The per-attempt timeout token is a `CancellationTokenSource(CallTimeout, TimeProvider)` linked to the caller's token. | `8d81991` | existing policy tests |
| L-1 / R1 | The three hold-based tests (start while held, 8 concurrent starts, killed run) use a 2 min call timeout and a 7 min lease, so a held call outlasts every 30 s wait instead of timing out after 5 s and retrying. | `1cce5db` | — |
| L-2 / QA L1 | Runner-level cancellation: `interrupted`, `finished_at` set, `OperationCanceledException` propagates, next run resumes with no duplicates. | `1cce5db` | cancellation (integration) |

**Reported, not edited (QA's file).** `SyncIsolationAndFencingQaTests.StaleWorkerThatLostItsLeaseDoesNotMoveTheWatermark` has the same L-1 dependency: it holds call 2 with the harness default `CallTimeout` of 5 s, so on a slow machine the held attempt times out, the policy retries an unheld call and the scenario changes. Remedy for QA: set `h.Options.CallTimeout = 2 min` and `h.Options.LeaseDuration = 7 min` at the top of the test.

### Follow-ups recorded (no code in T06a)

**Gate for T06b**
- **M-2 (rest).** `ConnectDbContext` has no company query filter or interceptor; company scoping is per query. T06b, which adds the HTTP read paths, adds a context factory bound to `ICompanyContext` or a save/query interceptor, plus an architecture or integration test that fails on an unscoped query.
- **F5 (rest).** A credential reference is not bound to its connection or company: any connection can name any allowed `env:` variable. T06b binds the reference per company/connection (naming convention or a lookup table approved by the architect) before a second connection exists.
- **F8.** Re-check `is_enabled` on lease renewal (a disabled connection should stop its running sync); set lock and statement timeouts on the page transaction.
- **G2.** The run's `triggered_by` actor is passed in by the caller and not verified at this level; T06b takes it from the authenticated user (T03).

**Gate for the first real adapter**
- **F6.** Wider redaction forms (adapter-specific encodings, hex, quoted/escaped JSON, partial matches in split strings) before any real credential is used.

**PP-05 / PP-06 and the threat model**
- **F7.** Dead-letter payloads and audit before/after values may hold personal data (names, emails, phones). Retention, purge and access rules go to PP-05/PP-06, and the Connect threat model gets an entry.

**T05**
- D-10 validation duplicated in the CRM port (§5 item 8) is merged with the API's validation.

**Smaller review items (none blocks T06a), one line and one gate each**
- **F9 (Info).** `MockErpAdapter()` leaves `ExpectedCredential` null, so the public constructor accepts any credential. Gate: T06b composition-root decision; the mock is registered only in Development/Test, never in a production composition.
- **F11 (Info).** `SyncRunner` trusts `request.CompanyId` (safe at library level). Gate: T06b takes the company from `ICompanyContext`, never from the request body, with a test proving it.
- **L-4 (Low).** The interim D-10 validation in `CrmAccountUpsertPort` is weaker than D-10 (country is any two capital letters, not ISO 3166-1; ad hoc email regex). Gate: T05 extracts one shared account-rules component that the port calls.
- **L-5 (Low).** The adapter architecture rules are too broad: any `Alias.Connect.*` project other than Abstractions/Runtime counts as an adapter, and products are matched by the `Alias.Crm` name prefix. Gate: T06b, before any new `Alias.Connect.*` project that the host must reference; adapters are identified by an explicit naming convention or marker.
- **N-2 (Nit).** Leases use the host clock (§5 item 7). Gate: PP-05, before several workers exist; leases are compared with the database clock (`now()`).
- **N-3 (Nit).** `Alias.Connect.Runtime` uses `Microsoft.Extensions.Logging.Abstractions` only transitively through EF Core (DEPENDENCIES §7.8). Gate: the next package update touching EF Core or the runtime; add an explicit reference once it can be done without rewriting `src/core/**` lock files.

### Lead decision: control characters

C0 control characters other than tab, CR and LF (so including `\v` and `\f`), and DEL, stay rejected to dead letters (`invalid:control-character`). This is visible and conservative: nothing is silently altered in CRM, and the record can be inspected. Revisit with real ERP data (first real adapter): if a Sage source legitimately carries such characters, decide then whether to normalise them instead.

## 9. Review round 2 (T06a-1..5, L3) — fixes

| Item | Fix | Commit | Tests (`SyncStallTests` unless stated) |
|---|---|---|---|
| T06a-1 | The watermark keeps `\|external id` only when the id is plain text (no C0 control character, no DEL, no lone surrogate) and fits; otherwise the timestamp only. A poison id can never make the watermark save fail and roll back the page on every run. | `7a4ffbe` | poison id last in a page never reaches the watermark; poison id last overall stores a timestamp-only watermark and the next run does not repeat it |
| T06a-2 | A run stops after the first page holding a future-dated record (the rest of the stream is later still). When the watermark cannot move past the run's starting timestamp, the run fails with the value-free summary "No progress possible …" after 2× `MaxRecordsPerRun` records or `MaxRunDuration`. | `7a4ffbe`, `4360a82` (test) | run stops after the first page holding a future record; stream stuck at the watermark timestamp fails at the ceiling, a further run fails the same way without skipping T010/T011, and raising the limit lets the group through (23 accounts, 23 links) |
| T06a-3 | Lone UTF-16 surrogates in the external id, a field key or a value → dead letter `invalid:encoding` (Npgsql cannot encode them); `Clean()` replaces them with U+FFFD in the dead-letter id and payload. | `7a4ffbe` | lone surrogates in a name or an external id are dead lettered and the watermark advances |
| T06a-4 | The run-row query at the end of a page filters on the company as well as the run id. | `7a4ffbe` | existing suite |
| T06a-5 | When every record of a page of 2+ records fails with the same SQLSTATE, the fault is systemic (schema, constraint, permission): the page fails and rolls back instead of dead-lettering every record. | `7a4ffbe` | one SQLSTATE for every record fails the page (fault hook `RecordingAuditPort.FailEveryCallWithSqlState`) |
| T06a-L3 | A record already dead-lettered with the same external id, reason and change timestamp is not added again (logged as `ConnectRecordDeadLetterKnown`). Round-2 fix: the check first cast `payload ->> 'changedAt'` to `timestamptz` and compared it with a `DateTimeOffset` parameter; PostgreSQL rounds the 100 ns text to microseconds while Npgsql truncates the parameter, so it missed about half the time (7 dead letters instead of 4). It now compares the jsonb value written to the payload (`payload -> 'changedAt' = CAST(@p AS jsonb)`), parameterised. | `7a4ffbe`, `f1d4598` | future-dated records: 4 dead letters after two runs; `SyncLimitsTests` future change: one dead letter across runs |

The stuck-stream test first expected 23 accounts at the ceiling; 21 is correct (12 fixture accounts + T001–T009; T010 and T011 sort after the 10 records read before the ceiling). The expectation was fixed, not the code.

**Actual results** (worktree, Windows 11, Docker Desktop 29.9.3, .NET SDK 10.0.404, 2026-12-22, at `4360a82`):

| Command | Result |
|---|---|
| `dotnet build AliasBusinessSuite.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format AliasBusinessSuite.slnx --verify-no-changes` | clean |
| `dotnet test --project tests/Alias.Crm.IntegrationTests -c Release --no-build -- --filter-namespace Alias.Crm.IntegrationTests.Connect` | total 42, failed 0, succeeded 42, skipped 0 |
| `dotnet test -c Release` (repo root) | **total 214, failed 0, succeeded 214, skipped 0** (integration tests 2 m 59 s on real PostgreSQL) |

Not run: `scripts/ci.sh` / `scripts/ci.ps1` and a fresh-clone CI. `dotnet restore --locked-mode` fails on every branch until PR #15 (Identity.Core 10.0.15, CVE-2026-133289) is merged; no package version was changed on this branch.

**Known limits**
- A real group of records sharing one change timestamp that is larger than 2× `MaxRecordsPerRun` fails every run ("No progress possible") until the limit is raised. Nothing is skipped or lost, but the connection does not move until an administrator raises the limit.
- The systemic SQLSTATE rule applies only to pages of 2+ records, and only when every record of the page reached the database (a page mixing validation rejects with a systemic error is dead-lettered record by record). A one-record page failing with a systemic error is dead-lettered as `database:<sqlstate>`; the next multi-record page then trips the rule.
- No index serves the duplicate dead-letter check. It uses `ix_dead_letters_company_id_connection_id` and then filters the connection's dead letters, so each poison record costs a scan of that connection's dead letters. Not needed in M1 (mock data, a handful of rows). Needed before the first real adapter syncs real volumes, or as soon as a connection can keep more than a few thousand dead letters without purge (PP-05 retention): add `(company_id, connection_id, object_type, external_id)` in a migration owned by `database`.

## 10. Review round 3 (range `86c21bf..3b85af4`) — fixes

| Item | Fix | Commit | Tests |
|---|---|---|---|
| S-1 (Medium) | The watermark `\|external id` suffix is diagnostic only (resume reads the timestamp; the in-run cursor is in memory). It is now written only when the page's last watermark record was **applied to CRM** (created, updated or unchanged; that id is already in `external_links`) and the redactor does not flag it. A rejected or credential-bearing record gives a timestamp-only marker. An empty id gives a timestamp-only marker (no trailing `\|`). Resume is unchanged. | `90b489a` | `SyncRedactionTests`: credential as the id of the last record of page 1 (theory: raw, URL-encoded, Base64): the watermark after page 1 is `2026-11-02T08:04:00.0000000+00:00`, and no form appears in any company row (sync_watermarks, dead_letters, …) or the logs. Unit: the marker holds the timestamp only when the id is excluded, empty, contains a tab, or has a lone surrogate. |
| S-2 (Low) | The dead-letter duplicate check runs only when the stored id **is** the raw id (cleaning, redaction and truncation changed nothing). It compares the **whole payload** as jsonb (`payload = CAST(@json AS jsonb)`, parameterised) instead of the change timestamp only. | `3fcfd1d` | `SyncDeadLetterDedupeTests`: `D\u0001` and `D\u0002` (both stored as `D\uFFFD`) get two dead letters; the same rejected record re-read by a second run is dead-lettered once; a changed payload with the same change timestamp gets a new row |
| L-2 (Low) | The id parameter is `CAST(… AS text)`, so a null compares typed. | `3fcfd1d` | empty external id dead-lettered once across two runs (`external_id` null, `invalid:external-id`) |
| S-4 (Info) | The summary separates new from known dead letters: "N record(s) failed: X sent to dead letters, Y already there." `records_failed` still counts every failed record. Page log 6003 says "failed". | `3fcfd1d` | the summary is asserted in the S-2 tests |
| M-1 (Medium) | `AccountUpsertResult.DatabaseSqlState` (init) and `RejectedByDatabase(reason, sqlState)`. `CrmAccountUpsertPort` returns the SQLSTATE of the 23xxx it catches. The runner counts every rejection carrying a SQLSTATE in the systemic rule, whether the port caught it or the runner did. | `7d8567c` | `SyncSystemicConstraintTests`: test-only `CHECK (false) NOT VALID` on `crm.accounts` in its own database `alias_test_connect_systemic`, provisioned and migrated like `SeederTests`, in the serialised `SharedProvisioning` collection; no migration edited. Result: run `failed`, "same database error (23514)", no dead letters, accounts or watermark. Before the fix: `partial`. |
| N-1 (Nit) | One internal `TextChecks` helper (control characters, well-formed UTF-16, plain text, `Clean`) for the runner and `ChangeMarker`. No behaviour change. | `18c8df6` | existing suite |
| N-2 (Nit) | The raised-limit run of the stuck-stream test also asserts `RecordsRead` 12, `RecordsCreated` 2 and the final watermark `2026-11-02T08:12:00.0000000+00:00\|T011`. | `3fcfd1d` | `SyncStallTests` |
| S-3 / L-1 (Low) | Documented, not implemented (see Known limits). | docs commit | — |
| S-5 (Info) | Lead decision recorded: no change (see below). | docs commit | — |

**TDD.** The 12 new test cases were written first and run against `3b85af4`. 8 integration tests failed for the reported reasons:
- the credential appeared in the marker (3 cases);
- the two cleaned ids collapsed into one dead letter;
- the changed payload was deduped;
- the summary was not split;
- the constraint run ended `partial`;
- the empty-id marker was `ts|`.

Null-id dedupe itself already worked; it was untested. The unit tests do not compile against the old `Format` signature.

**Behaviour change (S-2 rule).** A record whose stored id differs from its raw id (control character, lone surrogate, credential, longer than 200) gets a new dead letter on every read. Such a record is re-read only while it sits at the watermark timestamp (overlap) or is future-dated, so it adds one row per run (unbounded across runs; see the round-4 correction in Known limits and §11). `SyncStallTests` "poison id last overall" now expects 2 dead letters after two runs, and the S-1 test expects 2 (`C0004[REDACTED]`).

**Null-id records.** An empty ERP id is stored as `external_id` null. It counts as unchanged, so the duplicate check applies: null-id records merge only when reason and whole payload (change timestamp and fields) are equal, which means they are the same record.

**Lead decision S-5.** External ids are logged as-is in 6005/6009 (`ConnectRecordDeadLettered`/`ConnectRecordDeadLetterKnown`) after redaction and cleaning. Tab, CR and LF are allowed in ids, so a CR/LF can split a line in a plain-text log sink. No change: logs are structured (`ExternalId` is a separate property). Revisit if a plain-text sink is added.

**Correction to §9 Known limits.** The systemic SQLSTATE rule now also sees database rejections caught inside the CRM port (M-1). The rest of that bullet still holds: pages of 2+ records only, and only when every record of the page failed in the database.

**Actual results** (worktree, Windows 11, Docker Desktop 29.9.3, .NET SDK 10.0.404, 2026-12-22, at `7d8567c`):

| Command | Result |
|---|---|
| `dotnet format AliasBusinessSuite.slnx --verify-no-changes` | clean (exit 0) |
| `dotnet build AliasBusinessSuite.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet test --project tests/Alias.Crm.IntegrationTests -c Release --no-build -- --filter-namespace Alias.Crm.IntegrationTests.Connect` | total 50, failed 0, succeeded 50 |
| `dotnet test -c Release` (worktree root) | **total 226, failed 0, succeeded 226, skipped 0** (integration tests 3 m 21 s on real PostgreSQL 18.6) |

The first attempt of the targeted run failed on every test with "Failed to connect to Docker endpoint" because Docker Desktop was down (confirmed by the lead). That was environmental; the run was repeated once the engine was up.

Not run: `scripts/ci.sh` / `scripts/ci.ps1` and a fresh-clone CI. `dotnet restore --locked-mode` still fails until PR #15 merges. No package version or lock file changed.

**Known limits (added)**
- **S-3 / L-1: stall by a hostile page.** If an ERP returns a page of 2+ records that all fail with the same 22/23 SQLSTATE, the systemic rule fails and rolls back that page on every run, and the connection does not move. Nothing is lost and the failure is visible (`failed`, "same database error (…)").
  - Not implemented. A fallback after N failed runs needs durable per-page failure state: there is no column for it, and migrations belong to `database`. Deriving it from `error_summary` text would be brittle. The fallback would also dead-letter whole pages during a genuine schema fault, which is the case the rule protects.
  - **Gate: before the first real adapter.** Add a per-(connection, object type) consecutive-systemic-failure counter in a `database`-owned migration. After N runs (configurable, e.g. 3) failing systemically at the same watermark, fall back to per-record dead-lettering for that page and log a warning. Or the owner/architect decides that an administrator action is required instead.
- **Dead-letter growth for altered ids** (S-2 rule, above). *Corrected in round 4 (code review L-A, security R3-L1): this is not bounded.* It is one new row per run per such record, so growth is **linear in the number of runs** for as long as the ERP is quiet (the record stays at the watermark timestamp) or the record is future-dated, up to about 2 × `MaxRecordsPerRun` new rows per run. PP-05 retention and reprocessing cover the purge, but only once they exist. See the gate in §11.

## 11. Review round 4 (both reviewers APPROVE on round 3) — small fixes

Rebased by the lead onto `main` `f77d42e` (PR #15: ASP.NET Core / EF Core 10.0.15 → 10.0.16).

| Item | Fix | Commit | Tests |
|---|---|---|---|
| Lock files | `dotnet restore --force-evaluate`. Only `tests/Alias.Connect.Tests/packages.lock.json` changed (created on this branch with 10.0.15, now 10.0.16). The other lock files showed line-ending noise only and were left untouched. `Directory.Packages.props` was not changed. | `666d4fb` | `dotnet restore AliasBusinessSuite.slnx --locked-mode` exit 0 |
| L-B (Low) | `CrmAccountUpsertPort.Validate` counts Unicode scalar values (`EnumerateRunes`), the way PostgreSQL counts `char_length` and `varchar(n)`. This applies to name (2–200), code (≤ 30), email (≤ 254), phone (≤ 30) and city (≤ 100). ICE and country code are ASCII regexes, so their lengths are unaffected. Checked against `CrmDbContext`: no other length rule exists. Before the fix, the UTF-16 max-length checks were stricter than the database and the name minimum was looser. | `e31df6d` | `SyncTextLengthTests`: (1) a name of one astral character (U+20000) is dead-lettered `invalid:name:length`, not `constraint:…`; (2) a page made only of two such records (page size 2) ends `partial` with 2 validation dead letters, not `failed` by the systemic rule; (3) a name of 200 astral characters and a city of 100 are accepted, 201 is `invalid:name:length`. |
| L-C (Low, test gap) | Test only. | `5b1ec16` | `SyncSystemicConstraintTests`: `CHECK (name <> 'Client fictif 03 (synthétique)') NOT VALID` in its own database `alias_test_connect_one_rejected`. The run ends `partial` with one `constraint:ck_test_reject_one_name` dead letter (C0003). The 11 other accounts and links are committed, and the watermark is `…08:12…\|C0012`. |
| Nit | The per-test databases of `SyncSystemicConstraintTests` are dropped `WITH (FORCE)` before creation (a leftover in a reused container) and in the test class's `DisposeAsync`. | `5b1ec16` | both tests pass |
| L-A / R3-L1 | §10 Known limits corrected: dead-letter growth for altered ids is not bounded (see below). | docs commit | — |

**TDD.** The three L-B tests were written first and run against `666d4fb`, and all three failed for the reported reasons:
- reason `constraint:ck_accounts_name_length` instead of `invalid:name:length`;
- the two-record page ended `failed` (systemic rule);
- the 200-character astral name was rejected, so 12 records were created instead of 13.

The L-C test is a coverage test and passed on first run. To check that it can catch a regression, the systemic rule was temporarily weakened to "any database failure on a page". The L-C test then failed (`failed` instead of `partial`), and the change was reverted before commit. The nit has no test of its own.

**Gates recorded (not implemented in T06a)**
- **Gate before any scheduled or automatic trigger (T06b or a scheduler): dead-letter growth for altered ids.**
  - The problem: a record whose stored id differs from its raw id (control character, lone surrogate, credential, longer than 200) bypasses the whole-payload dedupe. It gets one new dead letter per run while the ERP is quiet or the record is future-dated, which is linear in the number of runs and up to about 2 × `MaxRecordsPerRun` new rows per run. With manual runs only (M1) this is visible and slow. A trigger that runs every few minutes would make it unbounded growth.
  - Required before such a trigger, pick one:
    - (a) Store a keyed digest of the raw id in the dead-letter payload (HMAC-SHA256 under a server-side key from the secret store; never the raw id, never an unkeyed hash, which a dictionary attack would reverse for short ids). The whole-payload dedupe then applies again.
    - (b) Cap new dead letters per run and per (connection, reason, change timestamp), and count the excess in the run summary.
  - Also required: the `(company_id, connection_id, object_type, external_id)` dead-letter index (§9 Known limits) and PP-05 retention.
- **Gate before the first real adapter: redactor coverage (security R3-I1).** `CredentialRedactor` matches the raw credential, `Uri.EscapeDataString` (uppercase percent-encoding) and padded standard Base64 only. It misses:
  - lowercase percent-encoding;
  - form encoding (`+` for space);
  - Base64url;
  - unpadded Base64;
  - partial matches (a credential cut by the source, or split across fields).

  Partial matches remain a residual risk even after the other forms are added. A real adapter's driver errors and connection strings can use any of these forms. Add the forms with tests, and record the partial-match residual in the threat model.

**Actual results** (worktree, Windows 11, Docker Desktop, .NET SDK 10.0.404, 2026-12-22, at `5b1ec16` plus this docs change):

| Command | Result |
|---|---|
| `dotnet restore AliasBusinessSuite.slnx --locked-mode` | exit 0 |
| `dotnet format AliasBusinessSuite.slnx --verify-no-changes` | clean (exit 0) |
| `dotnet build AliasBusinessSuite.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet test -c Release` (worktree root) | **total 230, failed 0, succeeded 230, skipped 0** (integration tests 2 m 59 s on real PostgreSQL 18.6) |
| `bash scripts/ci.sh` (from the worktree, at `5b1ec16` plus this docs change in the working tree) | **CI RESULT: FAIL (6 of 19 gates not passed)**. 13 PASS: exception expiry, restore locked, format, build, `dotnet test` (134 s), pnpm install, web format/lint/typecheck/test/build, semgrep rule tests, semgrep ALIAS rules (0 findings). The 6 failures are environmental, listed below. |

**The 6 failing CI gates (none caused by this branch's code):**
- **toolchain versions:** Node 24.22.3 on this machine, 24.14.0 pinned (known).
- **gitleaks, trivy vulnerabilities, trivy licences, sbom:** the scans do not run from a git worktree.
  - In a worktree `.git` is a file that points to `D:/Dev/ALIAS/AliasBusinessSuite/.git/worktrees/m1-06`, which does not exist inside the container.
  - gitleaks fails with "fatal: not a git repository … git ls-files failed".
  - Both trivy gates fail because Docker cannot mount the tmpfs on `/src/.git` ("not a directory").
  - sbom fails only because `artifacts/trivy-vuln.json` is missing.
- **semgrep scan (registry packs):** `semgrep.dev` did not resolve from the container (`NameResolutionError`), so the registry baseline comparison could not run.
- **Not verified on this branch:** gitleaks, Trivy and the registry Semgrep packs. Run them from a normal clone, or let GitHub Actions CI run them on the PR.

CI also warned that **EX-03** (minimatch, ESLint tooling) expires on 2026-12-31, in 9 days.

The lock-file refresh for 10.0.16 closes the earlier "restore --locked-mode fails until PR #15" note in §9 and §10.
