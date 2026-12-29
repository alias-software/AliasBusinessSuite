# M1 · T05 — CRM accounts API, scoped idempotency, OpenAPI document and drift check (Day 5) → review gate #1

- Owner agents: `qa` writes the acceptance and contract tests first (failing), then `backend` implements. Reviewers at **review gate #1**: `code-reviewer`, `security-reviewer`, `qa` (+ `performance` on the list endpoint, quick pass).
- Branch: `m1/05-accounts-api` (worktree `.claude/worktrees/m1-05`). Branch from `main` once T03 and T04 have merged. To start before that, branch from `origin/m1/04-audit` and rebase after the merges; the lead decides.
- Sources:
  - M1 milestone §3 (D-10 field rules), §4 (API) and §5;
  - ADR-0008 (OpenAPI, problem details, pagination, idempotency), ADR-0004 (company scope) and ADR-0006 (audit in the same transaction);
  - T03 handover "Follow-ups → T05";
  - T06a handover §5.8 and code review L-4 (shared rules);
  - T08 handover §2.2–§2.3, review F3/F4 and security S5;
  - T03 code review N-06;
  - lead decision 2026-12-07: `Microsoft.AspNetCore.OpenApi` approved.
- Acceptance links: **AT-M1-03, 04, 05, 06, 07, 10, 20**, plus the "create writes exactly one audit event" part of **AT-M1-08**. Then **review gate #1** over T04 and T05 (and T03 if it is not yet reviewed as merged).

## Dependencies
- T03 (policies, `ICompanyContext`, antiforgery, problem helpers) and T04 (unit of work, `IAuditWriter`, guard, query filters). T05 can start on items 2, 5 and 6 against T04's published interfaces.
- The web contract test (item 6c) needs T08 on `main`. If T08 has not merged, QA adds that test in the T08 branch or right after the merge; the .NET side does not wait.
- T06a on `main` for item 2's port refactor. Otherwise that refactor moves to T06b.

## Scope (in)
1. **Endpoints** (`Alias.Crm`, minimal APIs mapped by `Alias.Crm.Host` under `/api/v1`). The company always comes from `ICompanyContext`; any `companyId` in the body is ignored (unknown JSON members are ignored, not rejected).
   - `POST /crm/accounts`:
     - policy `crm.accounts.create`; antiforgery (T03);
     - body `{ name, code?, ice?, email?, phone?, city?, countryCode? }`;
     - result **201** + `Location: /api/v1/crm/accounts/{id}` + the `Account` body;
     - `source = manual`; `created_by` and `updated_by` = the user; `created_at` = `updated_at` = UTC now;
     - one transaction (T04 unit of work) covers the account, one `crm.account.created` audit row (actor = user, company, object, outcome success, correlation id, `changes` per T04 item 3/8) and the idempotency record.
   - `GET /crm/accounts/{id:guid}`: policy `crm.accounts.read` → 200 `Account`. Unknown id or another company's id → **404** `not-found`.
   - `GET /crm/accounts?search=&page=&pageSize=`: policy `crm.accounts.read`.
     - `page` ≥ 1 (default 1); `pageSize` 1–100 (default 25).
     - `search` is trimmed, at most 100 characters, and matches name **or** code, case-insensitively, as a substring (`ILIKE` with `%`, `_` and `\` escaped, parameterised).
     - Order: `name`, then `id`. A page past the end → 200 with empty `items` and the true `totalCount`.
     - Response `{ items, page, pageSize, totalCount }`.
   - `Account` JSON is exactly T08 `contract.ts`: `{ id, name, code, ice, email, phone, city, countryCode, source: "manual"|"erp", createdAt, updatedAt }`. Optional fields are `null` when absent; times are ISO-8601 UTC. No `createdBy` or `companyId` is exposed.
2. **Shared account-rules component (T06a L-4).** `Alias.Crm/Accounts/AccountRules` is pure code, with no EF and no HTTP.
   - `Normalize`: trim every value; a blank optional becomes null; upper-case `countryCode` (invariant culture); a missing country becomes `MA`.
   - `Validate` returns violations `(field, rule, params)`.
   - The API maps violations to field errors (item 4). `CrmAccountUpsertPort` maps them to its existing value-free reason codes (`invalid:<field>:<rule>`; codes unchanged).
   - If T06a is on `main`, refactor `CrmAccountUpsertPort` to use it in this task.
   - Rules (M1 §3, D-10):
     - name required, 2–200;
     - code ≤ 30;
     - ICE `^[0-9]{15}$` with `RegexOptions.CultureInvariant`. Use ASCII digits only, **never `\d`**: .NET `\d` matches Arabic-Indic and full-width digits;
     - email ≤ 254, matching `^[^@\s]+@[^@\s]+\.[^@\s]+$` (the same pattern as the web client and the T06a port);
     - phone ≤ 30; city ≤ 100;
     - country in the **full ISO 3166-1 alpha-2 list** (item 3).
   - Lengths are counted in **Unicode code points** (`EnumerateRunes`), as PostgreSQL `char_length` and `varchar(n)` do. Example: a name made of one emoji is 2 UTF-16 units but 1 code point; it must give 400, not a check-constraint 500.
   - Any text containing U+0000 or another C0/C1 control character is rejected. PostgreSQL rejects NUL in text, the same root cause as T06a M-1.
3. **ISO 3166-1 list.**
   - A hard-coded list of the **249 assigned alpha-2 codes** in `Alias.Core.Domain` (a shared primitive, ADR-0008 convention). Do not use `RegionInfo` or ICU: their contents depend on the platform and the globalization mode.
   - Parity test: the list equals `web/packages/api-client/src/countries.ts` (parsed by the test) as a set. EH stays accepted; the picker question is with the owner (T08 handover §4).
4. **Problem details (stable contract; T08 F3).** Every error is `application/problem+json` with `type = "/problems/<slug>"`, a `messageKey`, and `traceId` or `correlationId`.
   - Validation errors use the **list form only**: `errors: [{ field, messageKey, params? }]`, with camelCase field paths. This settles the T08 §4 question.
   - Pinned mapping, written to `T05Contract.cs` by QA:

     | Case | Status | `type` slug | Problem `messageKey` | Field `messageKey` (params) |
     |---|---|---|---|---|
     | Name missing or blank | 400 | `validation-failed` | `validation.failed` | `validation.required` |
     | Name < 2 / > 200 | 400 | `validation-failed` | `validation.failed` | `validation.minLength` (`min`) / `validation.maxLength` (`max`) |
     | Code, phone, city, email too long | 400 | `validation-failed` | `validation.failed` | `validation.maxLength` (`max`) |
     | ICE not 15 ASCII digits | 400 | `validation-failed` | `validation.failed` | `validation.ice` |
     | Email invalid | 400 | `validation-failed` | `validation.failed` | `validation.email` |
     | Country unknown | 400 | `validation-failed` | `validation.failed` | `validation.countryCode` |
     | Control character in a field | 400 | `validation-failed` | `validation.failed` | `validation.invalidCharacters` (new) |
     | pageSize outside 1–100 | 400 | `validation-failed` | `validation.failed` | `validation.pageSize` |
     | page < 1 | 400 | `validation-failed` | `validation.failed` | `validation.page` (new) |
     | search > 100 | 400 | `validation-failed` | `validation.failed` | `validation.maxLength` (`max`) |
     | Malformed or unreadable JSON body | 400 | `validation-failed` | `validation.malformedBody` (new) | — |
     | Invalid `Idempotency-Key` header | 400 | `validation-failed` | `validation.failed` | `validation.idempotencyKey` (new), field `Idempotency-Key` |
     | Duplicate code in the company | 409 | `duplicate-code` | `crm.accounts.codeDuplicate` | `crm.accounts.codeDuplicate` on `code` |
     | Same key, different request | 422 | `idempotency-key-reused` | `idempotency.keyReused` | — |
     | Same key still in flight | 409 + `Retry-After` | `idempotency-request-in-flight` | `idempotency.inFlight` | — |
     | Unknown id / another company's id | 404 | `not-found` | `resource.not_found` (T03) | — |

     The `validation-failed` slug matters: the T08 client retries a 400 that has no known slug as an antiforgery failure.
   - The four keys marked "(new)" are added to `contract.ts` and to the fr/en/ar bundles by `frontend-ui` as a small follow-up. Until then the client shows its generic text, which is acceptable.
   - Anything not listed keeps T03's slugs (`unauthenticated`, `forbidden`, `antiforgery-invalid`, `rate-limited`, …).
5. **Idempotency (ADR-0008; AT-M1-10/20; T08 S5).**
   - **Mechanism.** An **endpoint filter** opted in per endpoint with metadata (operation name `crm.accounts.create`). Because it runs inside the endpoint, everything produced before the handler is never stored: 401, 403, the antiforgery 400, company-header 400/403 and rate-limit 429 (S5). It is reusable by T06b.
   - **Key.** The header is optional. It must be a single value of 1–200 visible ASCII characters; otherwise 400. Scope = (user id, `ICompanyContext.CompanyId`, operation, key).
   - **Fingerprint.** SHA-256 of the canonical request: method, route template, route values, and the body as **canonical JSON** (parsed, object keys sorted ordinally, no insignificant whitespace, number text kept).
   - **Flow, in one transaction (T04 unit of work).**
     - Set `SET LOCAL lock_timeout`, configurable, default 2 s.
     - INSERT the record with a null status. The unique index `(company_id, principal_id, operation, key)` decides:
       - **no conflict** → run the handler → store the response (status, `Location` header, JSON body) and set `expires_at` = now + 24 h → commit;
       - **conflict with a committed record**, same fingerprint, not expired → replay its status, headers and body (no second write, no new audit row);
       - **conflict with a committed record**, different fingerprint → **422**, nothing written;
       - **conflict with a committed record** that has expired → delete it and proceed as new;
       - **lock timeout** (the duplicate is in flight in another transaction, SQLSTATE `55P03`) → **409** `idempotency-request-in-flight` + `Retry-After: 1`.
   - **Only 2xx responses are stored.** Any other handler outcome (validation 400, 409 duplicate code, 5xx) rolls back, which releases the key.
   - Response bodies hold account data. They are company-owned, scoped to their user and expire after 24 h. The expired-row purge job is PP-05 / M2.
6. **OpenAPI and contract drift (ADR-0008; T08 F3).**
   - a. Add `Microsoft.AspNetCore.OpenApi`, exact version. Use the same 10.0.x patch as the other ASP.NET Core and EF packages (10.0.15) **if published on or before 2026-11-22**: **to verify on nuget.org**. Record the package and its transitive `Microsoft.OpenApi` (version and licence, **to verify**) in `docs/DEPENDENCIES.md` "T05".
     - Do **not** map a public `/openapi` endpoint. Obtain the document in process through `IOpenApiDocumentProvider`, which is injectable from .NET 10 per [Microsoft Learn, "Use the generated OpenAPI documents"](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/using-openapi-documents). Check the exact API against the pinned version.
     - No build-time generation package in M1.
   - b. Commit `openapi/crm.v1.json`. It covers every `/api/v1` endpoint present: the T03 auth endpoints, the accounts endpoints and the audit endpoint; T06b adds Connect. It includes request and response schemas, the security requirement and the problem responses. A document transformer adds two string-enum schemas: `AliasProblemType` (every slug) and `AliasMessageKey` (every key).
     - **Drift check:** a test in the `dotnet test -c Release` gate regenerates the document in process, normalises it (LF line endings, stable key order) and fails on any difference from the committed file, printing how to regenerate. The update is a documented local command, never automatic in CI. This keeps **19 gates**; a separate named gate is optional, and if added the count becomes 20 and devops edits both scripts.
   - c. **Web contract test (QA).** A Vitest test in `web/packages/api-client` reads `openapi/crm.v1.json` and fails when `problemTypes` or `serverMessageKeys` in `contract.ts` are not in the document's enums. It also checks that the `Account` properties match.
   - d. **Generating the TypeScript client** from the document (ADR-0008, via `openapi-typescript`) **slips to M2.** See open question 1.
7. **Permission and policy guard (T03 N-06).**
   - At start-up, the host fails if any endpoint's authorization metadata names a policy that is not in the permission list passed to `AddAliasWebSecurity`.
   - Architecture/integration test: every endpoint policy is registered, and every registered permission is granted to at least one seeded role. This catches typos and dead permissions.
   - The test uses a synthetic negative case.
8. **Docs:** handover `docs/milestones/M1-tasks/T05-handover.md` (actual commands and results, deviations, follow-ups), `docs/DEPENDENCIES.md` "T05".

## Tests first (`qa`, before implementation; real PostgreSQL 18 via Testcontainers, never mocked or skipped; AT ids in display names)
QA writes `T05Contract.cs` (paths, `Account` shape, the item 4 table, idempotency rules) and the failing tests below. Contract changes are agreed with QA and written there.

## Acceptance criteria
- **AT-M1-03:**
  - a SalesRep in A creates an account → 201 with `Location`;
  - the row has `company_id` = A, `created_by` = the user, UTC `created_at`, `source = manual`;
  - the response validates against the committed OpenAPI schema;
  - the drift test passes, and fails on a deliberately changed document (negative check recorded in the handover).
- **AT-M1-04 (unit + integration):** every row of the item 4 table returns the exact status, slug, field path and message key. Also covered:
  - Arabic-Indic and full-width ICE digits are rejected;
  - an ICE with leading zeros round-trips unchanged;
  - a one-emoji name → 400;
  - a name with U+0000 → 400 (not 500);
  - lower-case `ma` is accepted and stored as `MA`;
  - `XX` is rejected; `EH` is accepted.
- **AT-M1-05:**
  - get and list in A return only A's rows;
  - pageSize 101 → 400; page 0 → 400;
  - search by name and by code, case-insensitive;
  - `%` and `_` in the search are treated as literals;
  - a page past the end → empty items with the true total.
- **AT-M1-06:**
  - A user with B's id → 404; the list never contains B rows;
  - a multi-company user sees only the active company;
  - a non-member header → 403 plus a denial row (T03);
  - `companyId` in the body is ignored (the row is in A).
- **AT-M1-07:** ReadOnly create → 403 plus a denial row and no account; ReadOnly read → 200.
- **AT-M1-08 (create part):** a create writes exactly one `crm.account.created` row with the AT-08 fields in the account's transaction; a failed create (400/409) writes no success row.
- **AT-M1-10:**
  - the same key replayed → the same status, `Location` and body, and one row;
  - a duplicate code in the same company → 409 `duplicate-code` on `code`;
  - the same code in another company → 201.
- **AT-M1-20:**
  - same key + different body → 422 and no write;
  - the same key used by another user, in another company or for another operation → independent;
  - N = 8 concurrent duplicates → exactly one account; every other answer is a replay of the 201 or a 409 in-flight with `Retry-After`;
  - an expired record (clock advanced through `TimeProvider`) → treated as new.
- **S5:** with a valid `Idempotency-Key`, a request rejected by antiforgery (400), authentication (401) or permission (403) stores no idempotency record. A later valid request with the same key succeeds with 201.
- **N-06:** an endpoint requiring an unregistered permission makes the host fail at start-up (negative test). The registered-permission test passes.
- **F3:** the .NET contract test pins every slug and key in item 4. The web contract test (item 6c) passes against the committed document.
- No existing test weakened; T03 and T04 acceptance tests still pass.

## Review gate #1 (after Done)
The lead runs the `code-reviewer`, `security-reviewer` and `qa` subagents (+ a quick `performance` pass on the list query) on T04 + T05. Findings go to STATUS.md. Critical and High findings are fixed and re-reviewed before T06b merges.

## Rules
- Package versions exact, **published on or before 2026-11-22**, licences recorded; no paid dependencies. Only `Microsoft.AspNetCore.OpenApi` (approved) and its transitive dependencies are new.
- **Migrations are owned by T02/`database`.** The accounts and idempotency tables already exist. If a schema change is required (for example an index), stop and report it.
- Do not edit `.claude/**`. Edit `web/**` only for the item 6c test. Edit `src/connect/**` not at all; the port refactor in item 2 is in `src/crm/Alias.Crm/Connect`. CI-script changes only if a gate requires it; report first.
- Synthetic data only; no secrets in the repository.
- Small conventional commits on `m1/05-accounts-api`, each ending with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Push the branch; do not open a PR or merge.
- **Done** = `bash scripts/ci.sh` and `pwsh -NoProfile -File scripts/ci.ps1` both **PASS (19 gates)** from a fresh clone of the pushed branch, with the new PostgreSQL tests counted.

## Out of scope (and what may slip to M2)
- Account update and delete endpoints (M1 §2); Connect endpoints (T06b); web screens (T08).
- **May slip to M2 (no AT impact):** TypeScript client generation from OpenAPI (item 6d); the expired idempotency-record purge job (PP-05); trigram or full-text search indexes; a separate named CI gate for OpenAPI drift.

## Open questions
1. **TypeScript client generation (ADR-0008 says "generated from it").**
   - Options: (a) M1 keeps the hand-written `contract.ts` plus the item 6c contract test, and generation (a new web devDependency, `openapi-typescript`, subject to release-age and licence review) comes in M2; (b) generate in T05.
   - Recommendation: (a). No acceptance test depends on it, and it removes a new dependency from the last M1 days.
   - Decides: owner, because it defers part of an accepted ADR's wording.
2. Four new message keys (item 4). Routine; the lead assigns the `frontend-ui` follow-up.
