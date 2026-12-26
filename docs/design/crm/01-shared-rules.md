# CRM V1 — Shared rules

Status: **Validated by the product owner on 2026-12-26 (D-41): O-01 to O-16 as recommended.** O-07, O-08 and O-13 still need confirmation from the accountant and the legal adviser.

Every feature file relies on this one and states only its differences. Milestone name used in test IDs: **M2** (CRM V1).

## 1. Company scope
Nothing new; ADR-0004 and `docs/milestones/PITFALLS.md` apply to every table and endpoint:
- Every CRM table is company-owned: `ICompanyOwned`, `IsCompanyOwned()`, query filter, `(company_id, id)` unique key, `company_id` immutability trigger.
- References between CRM tables are composite foreign keys `(company_id, x_id)`.
- The company comes from `ICompanyContext` only. A `companyId` in a body is ignored.
- An id of another company answers **404**, exactly like an unknown id. This also holds for ids inside a body (`accountId`, `stageId`, …): 400 `validation.unknown_reference` on that field, the same for foreign and unknown ids.
- Row-level security (PP-01) will cover these tables before the pilot. Each migration therefore creates company-owned tables only, with no table that mixes companies.
- **Users are not company-owned** and `core.memberships` has no query filter. Any query that lists or checks users must filter on the active company explicitly (section 3).

## 2. Permissions and roles
Deny by default. Permission names follow the existing database format (`crm.<object>.<action>`). M1 permissions are unchanged.

| Permission | TenantAdmin | SalesManager | SalesRep | ReadOnly |
|---|---|---|---|---|
| `crm.accounts.read` (M1) | yes | yes | yes | yes |
| `crm.accounts.create` (M1) | yes | yes | yes | — |
| `crm.accounts.update` | yes | yes | own | — |
| `crm.accounts.archive` | yes | yes | — | — |
| `crm.contacts.read` | yes | yes | yes | yes |
| `crm.contacts.create`, `.update` | yes | yes | own account | — |
| `crm.contacts.archive` | yes | yes | — | — |
| `crm.leads.read` | yes | yes | yes | yes |
| `crm.leads.create` | yes | yes | yes | — |
| `crm.leads.update`, `.convert`, `.archive` | yes | yes | own | — |
| `crm.opportunities.read` | yes | yes | yes | yes |
| `crm.opportunities.create` | yes | yes | yes | — |
| `crm.opportunities.update` (includes stage moves) | yes | yes | own | — |
| `crm.opportunities.archive` | yes | yes | — | — |
| `crm.pipeline.manage` | yes | yes | — | — |
| `crm.tasks.read` | yes | yes | yes | yes |
| `crm.tasks.create` | yes | yes | yes | — |
| `crm.tasks.update`, `.archive` | yes | yes | own | — |
| `crm.activities.read` | yes | yes | yes | yes |
| `crm.activities.create` | yes | yes | yes | — |
| `crm.activities.update`, `.archive` | yes | yes | own | — |
| `crm.quotes.read` | yes | yes | yes | yes |
| `crm.quotes.create` | yes | yes | yes | — |
| `crm.quotes.update`, `.issue` | yes | yes | own | — |
| `crm.quotes.cancel` | yes | yes | — | — |
| `crm.quotes.configure` (VAT, numbering, issuer details, templates, logo) | yes | — | — | — |
| `crm.privacy.read`, `.manage`, `.approve`, `.configure` ([privacy](20-privacy-and-retention.md)) | yes | — | — | — |
| `crm.custom_fields.manage` ([custom fields](21-custom-fields.md)) | yes | — | — | — |
| `crm.records.manage_all` (write any record, reassign) | yes | yes | — | — |
| `crm.dashboard.read`, `crm.search.use` | yes | yes | yes | yes |
| `crm.data.import`, `crm.data.export` | yes | yes | — | — |

"own" = the write rule of section 3. The role still holds the permission; the rule narrows it.

**Where roles come from (TD-01).** Today the role catalogue exists only in the synthetic seeder, so a customer database would have no roles. The catalogue moves to one class in `Alias.Crm`, used by the seeder and by a new idempotent deploy command `db setup-company`. That command creates the standard roles and adds missing permissions, and creates the company's default pipeline. It never removes a permission. With the explicit option `--starter ma-provisional` it also loads the owner's Moroccan starting values (VAT codes, calculation, numbering, retention periods), marked as provisional ([quotes](16-quotes.md) §5). It is an infrastructure command (PP-15 rules).

## 3. Record owner: who sees, who writes
Recommended rule (**O-01**):
- **Read:** everyone with the read permission sees every record of the active company.
- **Write:** allowed when the user has the write permission **and** one of these holds:
  - the user owns the record;
  - nobody owns it (typical for customers that came from the ERP);
  - the user has `crm.records.manage_all`.
- **Create:** the creator becomes the owner. Setting or changing another owner needs `crm.records.manage_all`.

| Record | Who counts as owner |
|---|---|
| account, lead, opportunity, quote | its `owner_id` |
| contact | the owner of its account |
| task | its assignee or its creator |
| activity | its author |

A refused write answers 403 `forbidden` / `crm.record.not_owner` and writes one denial `crm.record.write_denied` with the object type and id. No existence leak: the user can already read the record.

**One visibility function (TD-02).** Every list, detail, count, search, dashboard figure and export starts from `CrmVisibility.Of<T>(user)`. Under O-01 it returns the company's rows. If the owner chooses private records instead, only this function changes, and counts follow automatically. An architecture test forbids `db.Set<T>()` for CRM entities in read endpoints outside this function.

**Owner list.** `GET /api/v1/crm/assignees?search=&page=&pageSize=` (permission `crm.accounts.read`) returns `{ id, displayName }` of enabled users with a membership **in the active company**, never their e-mail. Writing an owner id that is not such a user gives 400 `validation.unknown_reference`. A user who leaves the company stays on old records as owner; managers reassign them one by one in V1.

**Linked names.** A response that shows a linked object (`account: { id, name }`) sets the name to `null` when the user lacks the read permission for that object type.

## 4. Audit
- Every successful write adds one audit event in the same transaction, through `IAuditWriter`. Names: `crm.<object>.<past participle>`, for example `crm.contact.updated`.
- An update records only the changed fields. A `PUT` that changes nothing writes nothing, keeps the version and answers 200.
- Classification:

| Class | Fields |
|---|---|
| `Personal` (stored as "changed", without values) | person names, job title, e-mail, phone, mobile, customer address, every free text (description, note, task title and description, activity subject and body, reasons, quote notes and line descriptions) |
| `Plain` | account and lead company names **when the record has an ICE**, code, ICE, city, country, amounts, dates, statuses, ids, owner ids |

Person names and free text go further than D-31, which masks e-mail and phone only. D-42 asks to minimise personal data in audit events: a value that was never written needs no later anonymisation.
- **Customer without an ICE:** it may be an individual, so name and code are treated as `Personal`. This changes the M1 accounts audit slightly and is done in F3.
- A module declares its personal fields once. The audit builder and the erasure service both read that declaration, so they cannot disagree.
- **Custom fields** appear as `customFields.<key>` in the event of the record. Personal and text values are masked, and a new field is personal by default ([custom fields](21-custom-fields.md) §3).
- Reads are not audited, except exports, privacy requests and the audit API itself.

## 5. Transactions and idempotency
- Every state-changing endpoint uses `WithIdempotentWrite(operation)`. The filter owns the transaction, with or without a key. `Idempotency-Key` stays optional on the API; the web client always sends one on creates and actions.
- Operation name = permission-style name of the action, for example `crm.leads.convert`.
- Handlers call `SaveChanges`, never begin or commit.
- `WithJsonBody` gets an optional size limit per endpoint (default stays 64 KB). Quotes need 256 KB: 100 Arabic lines of 500 characters exceed 64 KB (**TD-03**). The other objects with custom fields need 128 KB.
- Idempotency records hold response bodies, so also personal data. The purge job is a **prerequisite before real customer data** (gate PP-20, plan item P4); this pack multiplies the volume.

## 6. Optimistic concurrency (TD-04)
**Token.** Every updatable table has `version integer NOT NULL DEFAULT 1`, mapped as a concurrency token next to `company_id`. A `SaveChanges` interceptor in Core increments it for entities marked `IVersioned`. PostgreSQL's `xmin` was rejected: it would work without a column, but it is not a stable value across dump and restore and is awkward to expose in a contract. The Connect account port also increments it, because it uses host-built contexts after T06b.

**Contract.** Responses contain `version`. `PUT` and every action (`archive`, `move`, `issue`, …) require it in the JSON body. Missing → 400 `validation.required`.

**Updates are `PUT` with the full set of writable fields.** Every writable member must be present, `null` to clear. A missing member gives 400 `validation.missing_member`, so that an older client can never erase a field it does not know. Custom fields follow the same rule inside `customFields`; if their definitions changed since the record was read, the answer is 409 `custom-fields-changed` (TD-112).

**Telling a stale update from a company-scope violation.** Today both end as 404. The shared helper `VersionedWrite` does this:

| Step | Result |
|---|---|
| 1. Load the row through the company filter | not found → **404**, no denial (as for a read) |
| 2. Check the write rule (section 3) | refused → **403** + denial |
| 3. Compare `version` with the request | different → **409** `stale-version` / `resource.stale_version`, no denial |
| 4. `SaveChanges`; on `DbUpdateConcurrencyException`, read the row again through the company filter, untracked | visible → a colleague won the race → **409** `stale-version` |
| 5. Same exception, row **not** visible | rethrown → the existing handler → **404** + `core.company.scope_violation` denial |

The test is therefore "can this company still see the row", never the exception type. The transaction is rolled back in every failing case. Exceptions that did not pass through the helper keep today's behaviour, which fails closed.

**Screen.** On 409 the form keeps the user's input, shows "This record was changed by someone else", and offers "Reload" and "Copy my changes". No automatic merge and no "overwrite anyway".

## 7. Archive, restore, delete
Recommended rule (**O-12**): business records are **archived, never deleted**.
- Columns `archived_at`, `archived_by`. `POST …/{id}/archive` and `POST …/{id}/restore`, both with `version`, both needing the archive permission.
- Archived records are read-only (409 `record-archived`), hidden from lists, search, pickers and the dashboard, and still reachable by direct link. Lists accept `archived=true`.
- Unique values stay reserved: the code of an archived account cannot be reused.
- Physical deletion exists only for draft quote lines, import previews, expired technical rows and unused configuration rows. Personal data is removed by **anonymisation**, approved by a person ([privacy](20-privacy-and-retention.md)), not deletion.
- **Restricted** records (a privacy mark) are left out of lists, search, pickers, dashboard and export, and refuse writes with 409 `processing-restricted`. The visibility function (TD-02) applies this for every module.

## 8. Validation and text
One rules class per object, shared by API, CSV import and lead conversion (as `AccountRules` is shared with Connect). Errors use the list form, at most one per field.

| Kind of text | Rule |
|---|---|
| Identifier, e-mail, phone | as `AccountRules`: no control or format character; phone loses bidi controls |
| Single-line text | as an account name: joiners and direction marks allowed, other control and format characters refused, needs a visible character when required |
| Multi-line text | same, plus line feed and tab; CRLF becomes LF |

Custom fields are validated by one class, `CustomFieldRules`, from the company's definitions (TD-113), called by the same three paths.

Everything is trimmed, blank becomes null, lengths count code points, and text is normalised to NFC. Dates without time are `date` (`YYYY-MM-DD`); instants are UTC.

**Business date (TD-05).** "Today" (overdue tasks, issue date, quote year) uses one deployment setting, `Alias:BusinessTimeZone`, default `Africa/Casablanca`. The company entity has no time zone.

**Money (TD-06).** `Money { amount: decimal string, currency }` as ADR-0008 prescribes, stored as `numeric(19,4)` + `char(3)`. C# uses `decimal` everywhere; `float` and `double` are forbidden for amounts, quantities, prices and rates, and an architecture test checks it. ADR-0002 lists a `Money` primitive in `Alias.Core.Domain`, but it does not exist yet: the foundation task creates it. The web `formatAmount` takes a JavaScript number; it gains a decimal-string input so that no amount passes through a float.

## 9. Lists, paging, sorting
- `GET /crm/<objects>?search=&page=&pageSize=&sort=&archived=` plus typed filters. Default 25, maximum 100, as M1.
- `sort` takes one name from a fixed list per object, `-` for descending; anything else gives 400 `validation.sort`. The id is always the last sort key.
- `totalCount` is computed on the visible, filtered query, never on the table.
- Unknown query parameters are ignored, as today.

**Search text (TD-07).** Searchable tables get a `search_text` column, written by the application: searchable fields joined, NFKD, combining marks removed, lower case. The search term is normalised in the same way. "societe" finds "Société", and Arabic text matches with or without diacritics. It replaces the M1 `ILIKE` on name and code.

**Index (TD-08, proposal to the `database` and `performance` agents).** GIN trigram index on `search_text` with `pg_trgm`. It ships with PostgreSQL and is a trusted extension, so a role with `CREATE` on the database can install it ([PostgreSQL 18: supplied extensions](https://www.postgresql.org/docs/18/contrib.html)); its index supports `LIKE` and `ILIKE` ([pg_trgm](https://www.postgresql.org/docs/18/pgtrgm.html)). To verify: that `alias_migrator` has this right, and that customer installations include the contrib package. Fallback: no index, with the measured search time recorded.

## 10. Errors added by this pack

| Status | Slug | When |
|---|---|---|
| 409 | `stale-version` | section 6 |
| 409 | `record-archived` | write on an archived record |
| 409 | `record-in-use` | archive or removal blocked by dependent records |
| 409 | `invalid-transition` | state change not allowed from the current state |
| 409 | `processing-restricted` | write on a record whose processing is restricted |
| 409 | `custom-fields-changed` | custom field definitions changed since the record was read |
| 403 | `forbidden` with `crm.record.not_owner` | section 3 |

Feature files list their own. All slugs and keys go into the OpenAPI enums and into the fr/en/ar translations.

## 11. Screens: common behaviour
- Pattern of Accounts: list page, create drawer, detail drawer over the list, URL for each. Opportunities and quotes use a full page for the detail, because they hold more than a drawer can.
- Navigation: Dashboard, Customers, Contacts, Leads, Opportunities, Quotes, Tasks, Settings. An entry appears only with its read permission. Below 768 px: bottom tab bar with four entries and "Plus" (D-28).
- **States, on every screen:** loading skeleton; empty (with a create action only if permitted); no search result; error with retry and reference; permission denied; not found; offline banner with writes disabled; stale version (section 6); archived banner.
- **Languages:** French by default, English, Arabic with mirrored layout. User text inside `<bdi>`. Codes, phones, e-mails, numbers and amounts stay left-to-right. Each feature has its own translation namespace.
- **Widths:** 1440 table with all columns; 768 secondary columns hidden; 390 cards, full-height drawers, sticky primary action.
- **Accessibility:** WCAG 2.2 AA. Status is icon plus text. Focus returns to the opener. Errors are linked to their fields and announced. No action needs dragging (SC 2.5.7). Targets at least 24 px, header controls 44 px.
- Routing stays in-house but becomes table-driven (**TD-09**). No new web dependency is needed. ADR-0003 already allows React Router and TanStack Query if this proves insufficient.

## 12. Module template (from Accounts)
```
src/crm/Alias.Crm/<Feature>/
  <Entity>.cs                entity, enums
  <Entity>Configuration.cs   EF mapping (IEntityTypeConfiguration)
  <Entity>Rules.cs           normalise + validate, pure code
  <Feature>Service.cs        application service: permissions, write rule, audit, SaveChanges
  <Feature>Endpoints.cs      HTTP only: read the request, call the service, map the result
web/apps/crm/src/<feature>/  page, drawers, bits, tests
web/apps/crm/src/locales/<lang>/<feature>.json
```
**Custom fields are part of the template**, not an extra for each module. An entity that implements `IHasCustomFields` gets the column mapping, validation, audit, the two contract members and the personal data holder. The web form and detail page add one shared component, `CustomFieldsSection`. In OpenAPI they are the same two members for all objects (TD-111).

Two differences from Accounts, both deliberate:
1. **An application service (TD-10).** In M1 the logic sits in the endpoint. Lead conversion and CSV import must reuse the same create logic, and ADR-0012/0013 require CLI and MCP to share it. Accounts is refactored first, without a contract change.
2. **One mapping class per entity (TD-11).** `CrmDbContext.OnModelCreating` would otherwise be edited by all three tracks.

Definition of done per module: company isolation (read, write, reference ids), permissions per role, write rule, audit content, idempotent create, stale version, validation, custom fields, paging, archive, OpenAPI, three languages, three widths, axe.

## 13. Helpers to move to Alias.Core.AspNetCore
From `AccountEndpoints`: LIKE escaping, page and page-size parsing, search parsing, `ToDatabasePrecision`, the generic page response, rule-to-`ProblemFieldError` mapping, and the generic OpenAPI conventions.
New: `VersionedWrite`, `IVersioned` and its interceptor, sort parsing, required-member check for `PUT`, search-text normaliser (pure part in `Alias.Core.Domain`), `Money`, business date, body-size option, raw-body reader with fingerprint (CSV upload), audit diff builder, custom field value types and rules (without tables).

CRM-specific rules (`CrmVisibility`, the write rule, role catalogue) stay in `Alias.Crm`.

## 14. Technical decisions

| Id | Decision |
|---|---|
| TD-01 | Role catalogue in `Alias.Crm`; idempotent `db setup-company` command |
| TD-02 | One visibility function for lists, counts, search, dashboard and export |
| TD-03 | Body size limit per endpoint; 256 KB for quotes |
| TD-04 | `version` column in body, 409 `stale-version`; stale and scope violation told apart by a re-read through the company filter |
| TD-05 | One business time zone per deployment, default `Africa/Casablanca` |
| TD-06 | `Money` primitive in Core; decimal strings end to end |
| TD-07 | Application-written `search_text`, accent-insensitive |
| TD-08 | `pg_trgm` index, proposal to verify by measurement |
| TD-09 | In-house table-driven router; no new web dependency |
| TD-10 | Application services hold the logic; endpoints stay thin |
| TD-11 | One EF mapping class per entity |
| TD-12 | No state change through `DELETE`; actions are `POST` with `version` |

Feature decisions continue the numbering in their own files.

## 15. Shared acceptance tests
These run for **every** module; each module adds its own case set.

| ID | Scenario | Level |
|---|---|---|
| AT-M2-001 | Another company's id in path or body: read, update, action → 404, or 400 `validation.unknown_reference`; nothing written; answer identical to an unknown id | integration |
| AT-M2-002 | Two users update the same version → one 200, one 409 `stale-version`; no scope denial written | integration |
| AT-M2-003 | A stub carrying the active company and a foreign id → 404 + one scope denial, never 409 | integration |
| AT-M2-004 | Concurrent update committed between load and save → 409, not 404 | integration |
| AT-M2-005 | Permission matrix: every role × every endpoint gives exactly section 2; denials audited | API-authz |
| AT-M2-006 | SalesRep writes own and unowned records; a colleague's → 403 + denial; only `manage_all` changes the owner | API-authz |
| AT-M2-007 | Audit: one event per write; personal fields and free text show no value; an unchanged `PUT` writes none | integration |
| AT-M2-008 | `PUT` with a missing member → 400 `validation.missing_member`, nothing erased | integration |
| AT-M2-009 | Archived record: hidden from list, count, search, dashboard; write → 409; restore works | integration |
| AT-M2-010 | Search ignores case and accents (Latin) and diacritics (Arabic); `%`, `_`, `\` are literal | integration |
| AT-M2-011 | Assignee list contains only enabled members of the active company, and no e-mail | API-authz |
| AT-M2-012 | Every read endpoint uses the visibility function; every entity has filter, version and composite keys; the seven objects of [custom fields](21-custom-fields.md) implement `IHasCustomFields`; no `float` or `double` in money or tax code | architecture |
| AT-M2-013 | Every screen state of section 11 in fr/en/ar at 1440/768/390; axe 0 serious or critical; keyboard-only path | e2e |
| AT-M2-014 | `db setup-company` twice → no duplicate, no removed permission | integration |
| AT-M2-015 | Migration from the M1 schema with M1 data keeps every account, with version 1 | integration |
