# M1 · T04 handover — audit service, request unit of work, company guard and query filters, audit read API

- Date: 2026-12-24 (round 2) · Branch: `m1/04-audit`, rebased by the lead onto `origin/main` 11ca830 (T03, T06a, T07b/T08 merged). **Committed locally, not pushed** (lead instruction: the lead pushes). Agent: `backend` (acceptance tests first by `qa`).
- Brief: `T04-audit.md` (on `origin/m1/status-2026-12-06`, not yet on `main`) · Acceptance: AT-M1-08 (except "create writes exactly one event", T05), AT-M1-16 (EF part), AT-M1-18 (audit API part), S-05, T03 follow-ups R3-1, R3-2, R3-3, N-1, N-2.
- Scope: brief items 1–6, 8, 9, 10. **Item 7 (`IConnectAuditPort`) moved to T06b — lead decision** (T06a was not on `main` when T04 was implemented; it is now, but item 7 stays in T06b with the T06b follow-ups below). The explicit-transaction writer overload it needs ships here.
- Round 1 reviews: `code-reviewer` CHANGES REQUESTED, `security-reviewer` APPROVE WITH CONDITIONS, `qa` verification with gaps; round 2 (below) answers them. Lead merges this into STATUS.md.

## Commits
- Round 1 (rebased hashes): 03be572 … 605a8ef (QA tests 03be572–b1d8aea; implementation f66e29c–8162b9d; docs f2c55bd; Semgrep fix **605a8ef `fix(core): plain C# where Semgrep 1.185 cannot parse (with-expression comma, nested index initializer)`**).
- Round 2: be5324b (M-1), 0ea12f6 (L-1, L-2, F-04, F-05, F-06), 6a68907 (F-13), 6ac89dd (L-4), a58082d (F-01, L-3), 3fa6956 (F-02, F-03, L-6, N-1, QA 4101 log), 32c3ed2 (F-11, QA 4102 log), 3a1a370 (F-02 IPv6 /32), 69087c1 (F-07), b0e1287 (scan findings, first attempt, superseded), b7d65b9 (N-1 behavioural, N-3), e1c67ef (flood control per the lead's rules), 5e8cc27 (aggregate ceiling), 8d4dea6 (aggregate per company, consumed only by written denials), plus this handover.

## Completed (brief items, as of round 2)
1. **Audit service** (`IAuditWriter` in `Alias.Core.Audit`, `CoreAuditWriter` in `Alias.Core.AspNetCore/Audit`). Contract documented on the interface:
   - `AppendAsync(entry, ct)` joins the transaction open on the scope's `IUnitOfWork`, otherwise its own short transaction; `AppendAsync(entry, DbTransaction, ct)` joins an explicit transaction on its connection; `AppendDenialAsync(entry)` opens its own connection from the host's `NpgsqlDataSource` (persists when the request rolls back), uses `AuditTimeouts.Denial` (10 s, not `RequestAborted`), passes through flood control, and refuses a `success` outcome. **Round 2:** `AppendDenialAsync(entry, floodSubject)` also keys flood control on an HMAC of the subject (failed logins: the normalised submitted name); the subject is never stored or logged.
   - Every row goes through a short-lived `CoreDbContext` on the chosen connection (no host options, nothing else tracked), so no pending change of the caller is saved or discarded (H-01 kept).
   - Plain INSERT, never read back; time = DI `TimeProvider` (UTC); correlation id = W3C trace id of `Activity.Current` unless given (null without an activity); `ClientIp` filled by the service only.
   - **Round 2 (F-13):** `ActorDisplay` (200), `ObjectId` and `CorrelationId` (100) are cut at that many Unicode scalar values (as PostgreSQL counts `varchar(n)`), never inside a surrogate pair; U+0000 and lone surrogates become U+FFFD (they previously failed the INSERT with `EncoderFallbackException`).
   - Every T03 denial call site uses `AppendDenialAsync`. Logout and revoke-sessions use `IUnitOfWork`.
2. **Request unit of work** (`Persistence/RequestUnitOfWork`, `Persistence/AliasDbContextOptions`): one `NpgsqlDataSource` per host; per DI scope one connection shared by every context registered with `services.AddAliasDbContext<T>(historyTable, schema)`; `IUnitOfWork` = begin/commit/rollback on that connection; a context joins the open transaction at its next `SaveChanges` and is detached at commit/rollback; no nested transactions; an open transaction is rolled back when the scope ends. **Round 2 (M-1):** integration tests for nested begin, scope end without rollback, two units of work in sequence, and an HTTP exception after `SaveChanges`.
3. **Redaction of `changes`** (`Audit/AuditChangesSerializer`): `{ "<field>": { "before", "after" } }`; `Secret` → `"[redacted]"`; `Personal` → `{ "changed": true }`; 8 KB cap measured on PostgreSQL's `jsonb` text; no changes → SQL NULL. **Round 2:**
   - L-1: values must be scalars (string, bool, integer types, decimal, double, float, Guid, DateTimeOffset, DateTime, DateOnly, TimeOnly, enums); anything else → `ArgumentException` whatever the classification (class doc corrected).
   - L-2 / QA D1 / F-13: numbers are measured as PostgreSQL prints `numeric` (fixed notation: `1e300` = 301 bytes), so doubles cannot bypass the cap; integration test checks `octet_length(changes::text)` ≤ 8192 for 20 fields of 1e300/1e-300.
   - F-04: names are normalised (NFKC, lowercase, every non-letter/digit dropped, format characters such as U+200B/U+00AD joined) before the secret net; fragments `password, passwd, pwd, passphrase, secret, token, credential, apikey, privatekey, connectionstring, connstr, securitystamp, cookie, authorization, session, pincode`; whole words `pin, otp, totp, hotp` (so `shipping`, `footprint` are not redacted).
   - F-06: a `Plain` field whose normalised name contains `email`, `phone`, `mobile` or has the word `tel` is stored as `{ "changed": true }`; the secret net wins.
   - F-05: `AuditFieldChange.ToString()` prints `Field` and `Classification` only.
4. **Client IP** (`Alias:Audit:ClientIp`: `Store` true, `Ipv4PrefixLength` 24, `Ipv6PrefixLength` 48): unchanged.
5. **Denial flood control** (`Audit/DenialFloodControl`, `Alias:Audit:DenialFloodControl`: `PermitLimit` 10, `Window` 00:01:00, `MaxPartitions` 10000 per pool, `MaxPartitionsPerActor` 16, `AnonymousIpv6PrefixLength` 32). **Final shape after round 2 (lead rules of 2026-12-24):**
   1. The first `PermitLimit` denials per key per window are always written; the first denial beyond writes one `core.audit.denials_throttled` row with `changes = {"action": …, "suppressed": n}` (`suppressed` only when n > 0: denials of the key suppressed since its previous throttled row) and one warning (EventId 4101); later ones write nothing.
   2. Key = (action, actor, company when trusted, target, anonymous). Actor = user id, `system:*` name, or `ip:` + client network (IPv4 /24, IPv6 **/32** for the key, F-02; the stored IP stays /48). Failed logins: target = HMAC-SHA-256 (per-process random key) of the normalised submitted name, for known and unknown names alike (no enumeration through flood decisions).
   3. Per-actor cap by LRU eviction: an actor holding `MaxPartitionsPerActor` partitions that brings a new key loses its least-recently-used partition; the new key gets a fresh one (no collapsing).
   4. **Aggregate ceiling** per (action, actor, company), outside the LRU set (company = the key's trusted company, i.e. the validated active company or, without an HTTP request, the entry's company; otherwise null; memberships bound these keys): for a key with a company or a target, every denial its partition decides to **write** consumes one of `MaxPartitionsPerActor × PermitLimit` (160) permits per window; suppressed repeats consume nothing. When spent: one throttled row for that window (with the suppressed count, which includes the unreported counts of evicted partitions), then nothing until the window renews. A flood in company A does not touch the same actor's aggregate in company B.
   5. Two pools (authenticated/system and anonymous, F-02), each with `MaxPartitions` keys and its own per-action overflow limiters; at the bound, idle partitions and aggregates are swept (once per window); if still full, further keys of that pool share one limiter per action and a warning is logged once per entry into overflow mode (EventId 4103 `AuditDenialFloodOverflow`).
   - **Bound:** per actor, action, company and window, from keys with a company or a target: at most the aggregate limit of written denials (160), plus one throttled row per key that reached its own limit (at most 160 / `PermitLimit` = 16), plus one aggregate throttled row. Globally bounded by the two pools (`MaxPartitions` keys and aggregates each, plus one overflow limiter per action). Single-host in-memory state.
   - Within an HTTP request the company is in the key only when it is the validated active company.
6. **SaveChanges company guard and query filters** (`Alias.Core.Companies/Persistence/CompanyScopeGuard`, `CompanyScopeOptionsExtension`, `UseCompanyScope`): as round 1, plus:
   - **F-01:** `CompanyId` is a concurrency token (`IsCompanyOwned`): UPDATE/DELETE carry `AND company_id = @original`, so a stub `{Id = B's id, CompanyId = A}` attached with `Update`/`Remove` matches no row. `CompanyScopeViolationHandler` maps a `DbUpdateConcurrencyException` on a company-owned entity to the same 404 + one `core.company.scope_violation` denial (a same-company row deleted meanwhile also ends as 404 + denial).
   - **L-3 (documented on the guard):** an explicit `DetectChanges()` (or anything that triggers it) after modifying `CompanyId` and before `SaveChanges` makes EF throw its own key-change exception first: still fails closed, but 500 and no audit row.
   - **L-4:** `RequestCompanyScope.SetForSystemActor` refuses while an `HttpContext` exists.
   - **F-11:** the 4102 warning logs the endpoint's route pattern (from `IExceptionHandlerFeature.Endpoint`), never `Request.Path`.
   - **N-3:** the architecture test checks that the filter is the company filter (compares the entity's `CompanyId` with `ScopedCompanyId`, reads `CompanyScopeEnforced`), with a negative control.
   - Contexts built without host options (seeder, migration bundle, design-time factories, T06a's `SyncRunner.NewContext()`, `CrmAccountUpsertPort`) are neither filtered nor guarded (open point 2).
8. **Personal data rule** (interim): by classification, plus the round 2 name-based net (F-06).
9. **Audit read API** `GET /api/v1/core/audit-events`: as round 1; **F-07:** `objectId` with a Unicode Cc or Cf character (incl. U+0000) or a lone surrogate → 400 `validation-failed` / `validation.object_id`, no read row.
10. **Docs**: `docs/DEPENDENCIES.md` §7.11 (no new package), this handover.

### T03 follow-ups
- R3-1, R3-2, R3-3, N-2: as round 1. **N-1:** `NOT starts_with(n.nspname, 'pg_')`; round 2 adds the behavioural test (QA probe made permanent with literal statements): CREATE on schemas `pgxqa`, `pg1qa`, `"PG_qa"` makes the host refuse to start.

## Deviations and decisions to confirm
- **`src/connect/**` edited (one file)**: `ConnectDbContext` gets the scope field and query filters (brief item 6 needs them). Lead to confirm.
- **QA tests changed:** none weakened. Round 2: `ForeignWriteProbe` (T04Support) became a `RouteEndpoint` with pattern `/api/v1/t04-probe/foreign-write/{**rest}` (same path still matches; needed for the F-11 log test).
- **One QA acceptance test fails as a consequence of the lead's rule "one key per submitted login name" — lead/QA decision needed:** `DenialFloodControlTests.AnonymousDenialsAreKeyedOnTruncatedIp` sends 7 + 7 failed logins with **14 distinct random user names** from one /24 and expects exactly 10 denial rows. Under the lead's rule 2 (one key per submitted name) each name's first denial is written: **14 rows**. Not modified (rule: do not weaken QA tests). Options: (a) QA changes the test to use one repeated name (then 10 rows + 1 throttled is still asserted), or to assert ≤ aggregate limit; (b) keep the old network-only key for logins (reopens F-03 and the enumeration finding).
- Backend round 1 unit test `PerActorPartitionCap` (collapse semantics) was replaced by the LRU tests (the collapse rule no longer exists).
- `IUnitOfWork` stays in `Alias.Core.Domain`. Audit API `validation-failed` carries an `errors` map. Correlation id without an activity is null.

## Open points (owner / lead / reviewers)
1. Owner: brief open questions 1 (personal data rule), 2 (IP truncation), 3 (tenant-level events slip to M2), 4 (membership filter exemption).
2. Filters and guard apply only to contexts built from host options (see T06b follow-ups).
3. Guard limits (documented on the class): `ExecuteUpdate`/`ExecuteDelete` and raw SQL bypass SaveChanges; L-3 above.
4. **Flood-control residuals for the owner to accept for M1 (F-02 and lead rules):**
   - an actor rotating names gets each name's first denials written until its aggregate for that company is spent (each row a real attempt); **once spent, further denials of that actor in that company, including first denials for new targets (a real account included), are suppressed until the window renews**, summarised by one throttled row with the suppressed count (no distinct-target count: it would need a per-window set of hashes, not trivial);
   - per host process only; a full pool falls back to one limiter per action (EventId 4103);
   - a suppressed count is reported only by a later throttled row (no time-based flush, M2) and is lost when an idle aggregate is swept;
   - **timing:** writing or skipping the INSERT takes different time for every denial type (predates round 2; no background writer added);
   - the HMAC key is per process: keys do not survive a restart (state is in memory anyway).

## Database agent (lead to assign)
- F-01 adds `.IsConcurrencyToken()` on `CompanyId` of the 8 company-owned entities. **No schema change**: `MigrationTests` (`HasPendingModelChanges`) passes. Checked in a throwaway export (scratchpad, deleted): `dotnet ef migrations add` would generate **empty Up/Down** for core, connect and crm; the snapshots differ only by `.IsConcurrencyToken()` on `CompanyId` (core: Membership, MembershipRole, IdempotencyRecord; connect: Connection, ExternalLink, SyncRun, SyncWatermark, DeadLetter; crm: Account) and by `ProductVersion` 10.0.15 → 10.0.16 (from main's package bump, unrelated). No migration or snapshot was written here; the database agent can refresh the snapshots at the next migration.

## Follow-ups
- **T05**: use `IUnitOfWork` (begin → change → `IAuditWriter.AppendAsync` → idempotency record → commit); set `CompanyId` from `ICompanyContext`; pass `AuditFieldChange`s with `email`/`phone` as `Personal` (scalars only); resolve contexts from DI (host options) only. A `DbUpdateConcurrencyException` on a company-owned entity is now a 404 + scope-violation denial: if T05 adds optimistic concurrency (e.g. `xmin`, 409/412), it must catch its own conflicts before the exception handler or the handler must tell the two apart.
- **T06b** (L-5):
  - item 7 `IConnectAuditPort` over `IAuditWriter.AppendAsync(entry, DbTransaction, ct)` (actor `system:connect`, actor id null, correlation = sync run id, `Personal` email/phone); replace the T06a `RecordingAuditPort` in the tests — **item 7 moved to T06b: lead decision**;
  - `src/crm/Alias.Crm/Connect/CrmAccountUpsertPort.cs:49` builds an unscoped `CrmDbContext` (`UseNpgsql(connection)` only: not filtered, not guarded). Move it to host-built options, or add `UseCompanyScope` with a `RequestCompanyScope` set by `SetForSystemActor(companyId)` (allowed only outside an HTTP request since L-4); same for `SyncRunner.NewContext()`;
  - **rename plan for the two `AuditFieldChange` types:** `Alias.Connect.Abstractions…AuditFieldChange(before, after)` (T06a) and `Alias.Core.Audit.AuditFieldChange(Field, Before, After, Classification)`. Proposal: rename the Connect one to `ConnectFieldChange` (Connect-internal, no field name, no classification) and map it to `Alias.Core.Audit.AuditFieldChange` in the `IConnectAuditPort` adapter, where email/phone become `Personal`.
- **Post-M1 / out of scope this round:** F-08 (audit read cost cap or keyset paging plus a rate limit), F-09, F-10 (T06b gate), F-12 (the lead deletes the backup branch after merge).
- **Deployment**: forwarded headers with known proxies before the client IP or per-IP keys mean anything behind a proxy (ADR-0011).

## Tests
- Round 1: QA acceptance tests all passed; backend tests `AuditChangesSerializerTests`, `AuditClientIpAndFloodControlTests`, `AuditReadApiDefaultsTests`, `DenialFloodControlCompanyRotationTests`.
- Round 2 added (red before green unless noted):
  - `Audit/UnitOfWorkTests` (4, M-1; coverage of existing behaviour, passed first run);
  - `AuditChangesSerializerTests` (+ L-1, L-2, F-04, F-05, F-06 cases; 41 failures before the fix) and `AuditChangesRedactionTests` (+2 integration: 12,790 bytes stored before the fix, cap 8,192);
  - `AuditWriterTests.TruncationKeepsSurrogatePairsWhole` (3, F-13; `EncoderFallbackException` before);
  - `RequestCompanyScopeTests` (2, L-4);
  - `Audit/CompanyStubWriteTests` (4, F-01; B's row was updated/deleted before);
  - `Audit/DenialFloodControlPoolTests` (F-02 pools + 4103 log, IPv6 /32, F-03 junk names, known/unknown equivalence, 4101 log; the 4101 test passed first run, the others failed on the round 1 code);
  - `Audit/ScopeViolationLogTests` (F-11 + 4102 log; failed before);
  - `Audit/AuditReadApiObjectIdTests` (12, F-07; 9 failed before);
  - `AuditClientIpAndFloodControlTests` (L-6 2 s windows with inconclusive guards; single denial written, known/unknown identical sequences, subject key, LRU eviction, fresh partitions after a window, aggregate bound with 3 × cap names × (PermitLimit + 1) round robin, evicted count reported, suppressed repeats do not drain the aggregate, aggregate per company, F-02 overflow, N-1 message; each failed on the code before its fix);
  - `HostStartupSafetyExtendedTests.HostRefusesCreateOnPgLikeSchema` (3, N-1; passed first run, regression guard);
  - `CompanyQueryFilterTests.FilterCheckRecognisesTheCompanyFilterOnly` (N-3).
- Not taken: code review nits N-2, N-4, N-5 (their text was not in the round 2 instructions; nothing guessed).

## Actual results (2026-12-24, local worktree, .NET SDK 10.0.404, Docker Desktop, Testcontainers PostgreSQL 18)
- Baseline after the lead's rebase (HEAD 605a8ef on 11ca830, before any round 2 change): `dotnet restore --locked-mode` exit 0; `dotnet build -c Release` 0 warnings, 0 errors; `dotnet test --solution AliasBusinessSuite.slnx -c Release --no-build` → **total 519, failed 0, succeeded 519, skipped 0**.
- Intermediate full run at 5e8cc27: total 621, failed 1 (the QA test named under "Deviations"), succeeded 620.
- Final verification at HEAD 8d4dea6 (code) + this handover:
  - `dotnet restore AliasBusinessSuite.slnx --locked-mode` exit 0.
  - `dotnet format --verify-no-changes` exit 0.
  - `dotnet build -c Release` 0 warnings, 0 errors, exit 0.
  - `dotnet test --solution AliasBusinessSuite.slnx -c Release --no-build` exit 2 → **total 623, failed 1, succeeded 622, skipped 0**. Architecture, Connect, Core and Crm.Tests pass. The single Crm.IntegrationTests failure is the QA test "S-05 anonymous denials are keyed on the truncated client IP: one /24 is capped, another /24 is unaffected" (`DenialFloodControlTests.AnonymousDenialsAreKeyedOnTruncatedIp`, expected 10, actual 14). This is the known conflict with the lead's "one key per submitted login name" rule, described under "Deviations". The test is left unmodified for a lead/QA decision.
  - Semgrep, pinned image 67518c174185, `p/csharp`, read-only mount, at 8d4dea6: 0 results, 0 errors, 177 files scanned.
- Not run this round: `bash scripts/ci.sh`, `pwsh -NoProfile -File scripts/ci.ps1`, gitleaks, a fresh-clone run (branch not pushed; lead pushes).
