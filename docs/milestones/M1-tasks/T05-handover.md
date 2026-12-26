# M1 · T05 handover — CRM accounts API, scoped idempotency, OpenAPI document and drift check

- Date: 2026-12-26 · Branch: `m1/05-accounts-api` on `origin/main` b99faaa. **Committed locally, not pushed** (the lead pushes). Agent: `backend`; acceptance tests written first by `qa` (6b68ba0 … 192733d).
- Acceptance: AT-M1-03 to 08 (accounts part), 10, 20, plus S5, F3, N-06 and D-34.
- No migration and no model snapshot change. No QA acceptance test for T05 was edited.

## Commits
- 1d76091 `feat(crm)`: shared account rules and ISO 3166-1 list, used by the Connect port
- 91f347a `feat(core)`: list-form validation errors, JSON bodies, idempotent writes, endpoint policy check
- f421023 `build(crm)`: Microsoft.AspNetCore.OpenApi 10.0.16 in the CRM host
- 6778b90 `feat(crm)`: accounts API and the committed OpenAPI document
- 4fd0beb `refactor(web)`: server message keys in snake_case (D-34)
- this handover

## What was built
1. **Accounts API** (`Alias.Crm/Accounts/AccountEndpoints.cs`): `POST /api/v1/crm/accounts`, `GET` list (search, filters, paging) and `GET` by id. An id of another company answers the same 404 as an unknown one, without a denial row. A non-GUID id falls through to the fallback policy (403).
2. **Account rules** (`AccountRules`): one set of rules for the API and `CrmAccountUpsertPort`. At most one violation per field, in the order required, invalid characters, length, format.
3. **Idempotent writes** (`Alias.Core.AspNetCore/Idempotency`): `WithIdempotentWrite(operation)`. The filter owns the transaction, with or without a key; the handler must not begin or commit. A 2xx commits the change, the audit event and the idempotency record together; anything else rolls back all three. Only `Location` and `Content-Type` are replayed as headers.
4. **Validation errors** in list form, `errors: [{ field, messageKey, params? }]`. The audit API keeps its top-level `messageKey`.
5. **Endpoint policy check** (N-06, `EndpointPolicyCheck`): the host refuses to start if an endpoint names an unregistered policy.
6. **OpenAPI**: `openapi/crm.v1.json` is generated in the tests from endpoint metadata and compared with the committed file. The host does not serve it. To update it, run the drift test with `ALIAS_UPDATE_OPENAPI=1`, which is refused when `CI` is set.
7. **Web**: the server message keys in `contract.ts`, the fake server and the tests use snake_case. Translation keys are unchanged.

## Decisions and deviations to confirm
- The idempotency claim does a SELECT before the INSERT, so a normal replay does not log a unique violation. Races are still settled by the unique index (3 attempts).
- `Alias:Idempotency:LockTimeout` (default 2 s, allowed 1 ms to 30 s) covers the claim only and is reset afterwards. It is set with `SET LOCAL lock_timeout`, as the brief prescribes.
- JSON bodies are capped at 64 KB; a larger body answers 400 `validation.malformed_body`.
- `page` has no maximum; the offset is computed in 64 bits.
- The auth, session and audit endpoints gained names, tags and OpenAPI metadata, and use the shared JSON body and query helpers.
- `/openapi/` is in `.prettierignore`, because the drift test writes its own format.
- The fake server now emits `validation.failed` instead of `request.validation_failed`.
- `Alias.Crm` now references the ASP.NET Core framework and `Alias.Core.AspNetCore`.

### Behaviour change in the Connect port
- The country must be in the ISO 3166-1 list. An existing account with another value is rejected on its next update.
- A name, code, phone or city containing a control character (tab, CR, LF, C1) is now dead-lettered with the runtime's existing code `invalid:control-character`. ICE, email and country keep `:format`.

### Lead decision 8 (404 mapping of `DbUpdateConcurrencyException`)
Accounts are only added and read in T05, so they cannot raise it. The one path that can is the deletion of an expired idempotency record by two requests at once. `IdempotencyClaims.TrySaveAsync` catches it. With that handling removed, the test for the race gets 404 instead of 201.

## Empty `Idempotency-Key` test (settled by QA, abc9ab0)
TestServer drops a request header with an empty value; Kestrel passes it on. QA confirmed this and moved the case to `AccountKestrelTests`, which runs the real host on Kestrel. No test fails any more; see "Combined branch".

## Limits and follow-ups
- Unicode format characters: decided and implemented in fix round 1 (below).
- Search uses `ILIKE` over the company's rows, without a trigram index (M2).
- Expired idempotency records are replaced when their key is reused, but nothing purges them (PP-05, M2).
- The `Location` header of the 201 is not described in the OpenAPI document.
- Frontend: translations are needed for the new keys `validation.page`, `validation.invalid_characters`, `validation.malformed_body` and `validation.idempotency_key`.
- TypeScript generation from the OpenAPI document is left to M2 (brief open question 1, owner).
- **T06b**: use `WithIdempotentWrite` for the HTTP writes, regenerate `openapi/crm.v1.json`, and move the port's DbContext to host options.

## Tests added by backend
- `Alias.Core.Tests/IdempotencyRequestTests` (9 cases).
- `Alias.Crm.IntegrationTests/Accounts/AccountTransactionTests` (9 cases). Two mutations were caught, then reverted: no handling of the concurrency exception (404), and no reset of `lock_timeout` (500).

## Package
`Microsoft.AspNetCore.OpenApi` 10.0.16 (MIT, published 2026-12-08), bringing `Microsoft.OpenApi` 2.13.0 (MIT, published 2026-10-19). See `docs/DEPENDENCIES.md` §7.12. Lock files refreshed.

## Results (2026-12-26, code at 4fd0beb)

| Check | Result |
|---|---|
| `dotnet restore --locked-mode` | exit 0 |
| `dotnet format --verify-no-changes` | exit 0 |
| `dotnet build -c Release` | 0 warnings, 0 errors |
| `dotnet test --solution AliasBusinessSuite.slnx -c Release --no-build` | **exit 2**: 991 total, 990 passed, 1 failed (the empty-key case above), 0 skipped; no 10048 errors |
| `pnpm run format:check`, `pnpm -r lint`, `typecheck`, `build` | exit 0 each |
| `pnpm -r --no-bail test` | 694 passed (api-client 141, i18n 36, eslint-plugin 116, ui 255, crm 146) |
| Semgrep 1.185.0 (67518c174185) `p/csharp`, `--strict --error` | 0 findings, 0 errors, 210 files |
| Semgrep `.semgrep/alias.yml`, `--strict --error --disable-nosem` | 0 findings, 360 files |
| Drift test with an edited title in the committed document | fails as intended; edit reverted |
| `CI=true ALIAS_UPDATE_OPENAPI=1` | refused as intended |

Not run: `scripts/ci.sh` as a whole, gitleaks, Trivy, a build from a fresh clone, and the code, security and QA reviews.

## Fix round 1 (2026-12-26, branch `m1/05-fix1` from 29e1077)

Security review: APPROVE. Code review: CHANGES REQUIRED (M-1, and the empty-key test, which QA owns). The other review findings go to the backlog.

### M-1: a client disconnect undid a finished write (df54cb5)
- Once the handler has returned, capture, record, commit and the rollback of a non-2xx result run on a 10 s server-side token instead of `RequestAborted`. A handler that is cancelled itself still rolls everything back and releases its key.
- During capture, `HttpContext.RequestAborted` is replaced by that token and restored afterwards. A capture that runs out of time throws.
- Framework behaviour, checked by a test: with `RequestAborted` cancelled, the JSON result of a 200 KB body is written truncated and no exception is raised.
- Unchanged: opening the transaction, claiming the key, and the rollback after a replay, 409 or 422 still use `RequestAborted`; nothing has been written for the caller at that point.
- Tests: `AccountDisconnectTests` (2), `StoredResponseCaptureTests` (3).
- Proof: before the fix, the disconnect test failed with `Assert.Single() Failure: The collection was empty` (no record). With only the capture token reverted, `StoredResponseCaptureTests` fails on the truncated body, but the integration test passes, because an account response is small.

### L-1 / L-6: invisible format characters (e3deb35)

| Field | Rule |
|---|---|
| `code`, `email` | every Cf, U+2028 and U+2029 refused |
| `phone` | bidi controls removed in normalisation, then as `code` |
| `name`, `city`, `search` | U+200C to U+200F and U+061C allowed; every other Cf, U+2028 and U+2029 refused |
| `name` | without a visible character: `validation.required` |

- "Visible" excludes spaces, control and format characters, combining marks alone, the Hangul fillers and the blank Braille pattern.
- The "visible" check comes first, so a name made only of refused characters is `required`, not `invalid_characters`.
- U+2028 and U+2029 at the ends of a value are trimmed as white space, as before; inside a value they are refused.
- `ice` and `countryCode` already refused these characters by their format.
- In the port, `email` keeps its reason `invalid:email:format`; the other fields use `invalid:control-character`.
- Tag-sequence emoji (the flags of England, Scotland and Wales) use Cf characters, so they are refused in names.
- The port validates the whole account on update: a stored value that breaks the new rules, even in an ALIAS-owned field, makes the next ERP change of that account a dead letter.
- The web client's own rules (`account-rules.ts`) were not changed: the server's answer applies.
- Tests: `AccountFormatCharacterTests` (156 cases), `AccountFormatCharacterApiTests` (9 cases).

### Results (code at e3deb35)

| Check | Result |
|---|---|
| `dotnet restore --locked-mode` | exit 0 |
| `dotnet format --verify-no-changes` | exit 0 |
| `dotnet build -c Release --no-incremental` | 0 warnings, 0 errors |
| Alias.Core.Tests / Alias.Crm.Tests / Alias.Architecture.Tests | 272 / 235 / 16, all passed |
| Integration, namespaces `Accounts` (with idempotency and OpenAPI) and `Connect` | 252 total, 251 passed, 1 failed (the known empty-key case) |
| Semgrep `p/csharp`, `--strict --error` | 0 findings, 0 errors, 214 files |

`openapi/crm.v1.json` is unchanged; the drift test passes. Not run in this round: the full integration suite (lead instruction), the web gates (no web change), the Semgrep ALIAS rules, gitleaks and Trivy.

## Combined branch and review results (2026-12-26, code at 00e0db2)

QA's commits (abc9ab0, 7d1f089) and fix round 1 are now on `m1/05-accounts-api`. The fixes were cherry-picked, so df54cb5 is a947c2c and e3deb35 is 00e0db2.

| Check | Result |
|---|---|
| Security review, round 2 | APPROVE |
| Code review, round 2 | APPROVE WITH NITS |
| QA, at 7d1f089 (before the fixes were combined) | PASS WITH NOTES; 998/998 .NET, 694 web |
| `dotnet build -c Release --no-incremental` | 0 warnings, 0 errors |
| Full `dotnet test --solution AliasBusinessSuite.slnx -c Release` | exit 0: 1168 total, 1168 passed, 0 skipped |

Rules for T06b when it reuses `WithIdempotentWrite`: the handler uses its own host-bounded token for everything, including the `connect.sync_run.started` audit row, and never `RequestAborted`. The request transaction stays open for the whole run, so size the connection pool for it.
