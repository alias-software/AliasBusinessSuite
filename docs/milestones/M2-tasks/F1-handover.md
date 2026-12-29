# M2 F1 handover: server foundation for the CRM modules

Branch `m2/f1-core`, from main 58b6c22. **State on 2026-12-29: code written, nothing built or run.** The lead asked for no
`dotnet` and no Docker until the message "PC free", which had not arrived.

## Still to do before review

1. `dotnet restore --force-evaluate`: `Alias.Core.AspNetCore` now references `Microsoft.AspNetCore.OpenApi` (approved package,
   same version). The lock files are not updated, so a locked restore fails until then.
2. Build, unit tests, `dotnet format --verify-no-changes`, Semgrep.
3. OpenAPI drift test. `openapi/crm.v1.json` was edited by hand for `MeUser.userName`; nothing else in it may differ.
4. Migration tests: the EF model must have no pending change (the mapping only moved to `AccountConfiguration`).
5. New and existing integration tests, then the full suite when the lead agrees.

## What each item gives

| Item | Result |
|---|---|
| 1 Shared helpers | `Alias.Core.AspNetCore/Http`: `ListPaging`, `PageRequest`, `PageResponse<T>`, `SearchTerm`, `SortOrders<T>`, `LikePattern`, `RuleMessages<T>`. `OpenApi/ApiDocument`. `Alias.Core.Domain`: `DatabaseTime`, `IRuleViolation<T>`, two checks in `UnicodeText` |
| 2 New helpers | `IVersioned`, `VersionIncrement` (installed by `UseCompanyScope`), `IsVersioned()`, `VersionedWrite`, `WithFullJsonBody`, `maxBytes` on both body readers, `SearchText`, `Money`, `BusinessCalendar`, `AuditFields<T>` (diff builder) |
| 3 Accounts | `AccountService`, `AccountSearch`, `AccountConfiguration`, thin `AccountEndpoints`, `CrmModule` (`AddCrm`, `MapCrmEndpoints`). `CrmDbContext` adds the company filter to every `ICompanyOwned` entity |
| 4 G2-04 | No default classification. `AccountAudit.Fields` is the one declaration, read by the API and the ERP port. `ConnectFieldChange` carries the classification; `Classify` is gone |
| 5 G2-06 | `WithAuditAction`, an architecture test with an empty allow-list, and one call per write endpoint (`AuditedEndpointTests`) |
| 6 G2-07 | A mapped `CompanyId` on an entity that is not `ICompanyOwned` fails; allow-list `AuditEvent` |
| 7 G2-05 | `MeUser.UserName` is not null; own commit |
| 8 Lookups | `RecordLookups` replaces `AccountLookups`, with the same two constant commands and the same query shape |
| 9 Test kit | Neutral names; `ApiSession.StartAsync(db, permissions)`; `ModuleContractTests` with a `ModuleDescriptor`; accounts is its first user |

## Decisions

- **Largest page.** One reader, but each list states its limit. The standard is 100,000 (audit). Accounts and connections stay
  unlimited, because a limit would change the contract and `?page=2147483647` is tested to answer 200. The lead may decide
  otherwise in F3.
- **New problem keys are not in the OpenAPI document yet.** `RecordProblemSlugs` and `RecordMessageKeys` are separate classes,
  because the document lists every constant of `ProblemSlugs` and `MessageKeys`.
- `AuditFieldClassification` moved to `Alias.Core.Domain`: Connect may not depend on `Alias.Core.Audit` (ADR-0014).
- The time zone is checked when the host starts (`Alias:BusinessTimeZone`, default `Africa/Casablanca`).

## For F3 and the modules

- **Version:** add `version integer NOT NULL DEFAULT 1`, implement `IVersioned` with `{ get; private set; } = 1`, call
  `IsVersioned()`. Without the initial 1, a context built without host options (seeder) would write 0.
- **Search:** add `search_text`, filled with `SearchText.Of(...)`, searched with `LikePattern.Contains(term.Normalized)`.
  A term made only of accents normalises to an empty text and matches everything.
- **Document:** add `RecordProblemSlugs` and `RecordMessageKeys` to `CrmOpenApiDocument` with the first endpoint that uses them,
  and translate the keys in the web client.
- **Every PUT:** `WithFullJsonBody`, then `VersionedWrite.OpenAsync`, validate, change, `TrySaveAsync`. False means 409
  `RecordProblems.StaleVersion()`.
- **A new object** needs: a service, an `IEntityTypeConfiguration`, an `AuditFields` declaration, `WithAuditAction` on each write
  with a call in `AuditedEndpointTests`, a class derived from `ModuleContractTests`, and its registration in `CrmModule`.

## Limits

- A conflict on a child row (a quote line) is answered 404, not 409: B2b should lock or update the quote header first.
- `WithFullJsonBody` checks the top level only.
- `AuditFields` has a fixed classification per field. "Name and code are personal when the account has no ICE" needs a
  conditional one, to add in F3.
- `SearchText` keeps invisible format characters, as designed. Decide before F3 stores values.
- The EF mapping of `Money` is left to B1. There is no rule yet for multi-line text.
- Not done, as agreed: raw body reader for CSV (C2), custom field value types (X1).

## Existing tests changed

| Test | Change | Reason |
|---|---|---|
| `AuditChangesSerializerTests`, `AuditChangesRedactionTests` | explicit `Plain` | no default any more |
| `ConnectAuditPortTests`, `ConnectHarness` | `ConnectFieldChange` with a classification | rename and new member |
| `SearchNormalisationTests` | calls `AccountSearch.Matching` | code moved |
| `CompanyQueryFilterTests` | two tests added | G2-07 |
| Integration tests | names only (`T05Contract` to `AccountsContract`, and so on); `AccountsApi.SalesRepAsync` now calls `ApiSession.StartAsync` | item 9 |

No assertion was removed or weakened.
