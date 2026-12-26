# Custom fields

Status: **Approved by the product owner on 2026-12-26 (D-45, D-46).** O-20 and O-21 are decided (section 11). The legal adviser still has to confirm the points at the end of section 11.

## 1. Scope and non-goals
An administrator adds a field in Settings, for example a date on quotes, without a developer and without an update. Each company has its own fields; other companies never see them.

| | V1 | After V1 |
|---|---|---|
| Where | customers, contacts, leads, opportunities, tasks, activities, quotes | quote lines (O-20; section 6 keeps the way open) |
| Types | text, number, amount, date, yes/no, drop-down list | multiple choice, link to a record, file |
| Options | required, default value, names in fr, en and ar, order, personal data, printed on quotes | conditional and calculated fields |
| Shown in | forms, detail pages, CSV, printed quote | list columns, filters, sorting, search, dashboard |
| ERP | never read or written | sync with Sage |

**Places left out of "any place possible", and why**

| Place | Reason |
|---|---|
| Quote lines | each field needs room in the editor and in a printed table that is already full; after V1 (O-20) |
| Companies, users, roles | they belong to Core and have no administration screens yet |
| Settings (VAT codes, stages, templates, numbering) | program rules depend on their exact content |
| Privacy requests, audit trail | evidence; its content must stay fixed |

A custom field only holds information. It never changes a total, a VAT amount, a permission or a stage.

## 2. Domain entities

### Where the values are stored (TD-110)

| | A. One `jsonb` column per record | B. One row per value | C. Real columns created at run time |
|---|---|---|---|
| Company isolation, row-level security (PP-01) | same row as the record, nothing extra | one more large table to protect | a column would exist for every company |
| Concurrency, transaction, erasure | covered by the record's `version` | the parent must be touched on every change | as A |
| Read and write | no join | up to 30 rows per record | as A |
| Type check by the database | no, by the application | partly | yes |
| Later filters and sorting | equality with a GIN index; ranges and sorting need more (below) | ordinary indexes | ordinary indexes |
| Migrations | none for a new field | none | **needs DDL rights, which the runtime role must not have** (ADR-0006); the EF model is fixed at build time |

**Recommendation: A.** C is excluded by ADR-0006. B is better only for filtering, which is not in V1, and costs more on every read, write, import and erasure.

What A means for later: PostgreSQL offers a GIN index for `jsonb` containment ([PostgreSQL 18, JSON types](https://www.postgresql.org/docs/18/datatype-json.html)), which suits "list equals X". Sorting and "between two dates" need an index for each field, which only the migration role can create. Before that feature, we choose by measurement between an operator command and a small typed index table filled from the column. No value has to be converted by hand: values are stored in a fixed format from the first day.

Every one of the seven tables gets `custom_fields jsonb NOT NULL DEFAULT '{}'`, with a check that it is an object. The column is created with the table, so that delaying a screen never needs a new migration.

| Type | Stored value |
|---|---|
| Text | string |
| Number | decimal string, `"12.50"` |
| Amount | `{ "amount": "1200.00", "currency": "MAD" }` |
| Date | `"2027-03-15"`, without time or time zone |
| Yes/no | `true` or `false` |
| List | the option's key |

An empty field is not stored. An unanswered yes/no is therefore different from "no".

### Definitions
**`crm.custom_field_sets`**: `(company_id, object_type)` unique, `version`, `schema_version`. It protects the whole list of fields of one object against two administrators at once. `schema_version` rises only when a change affects what a valid value is (field added, archived or restored; required, length, decimals or options changed). Renaming or reordering does not touch it.

**`crm.custom_field_definitions`**

| Field | Type | Rules |
|---|---|---|
| `object_type` | enum | one of the seven objects |
| `key` | varchar(40) | generated from the French name (`date_livraison`), lower-case letters, digits, `_`, not ending in `_currency` (CSV); unique per company and object; **never changes, never reused** |
| `type` | enum | **never changes** |
| `name_fr`, `name_en`, `name_ar` | varchar(60) | French required |
| `is_required` | boolean | section 5 |
| `default_value` | jsonb | valid for the type |
| `max_length`, `is_multiline` | integer, boolean | text: up to 500 characters on one line (default 200), up to 2,000 on several |
| `decimals` | integer | number: 0 to 4 |
| `is_personal` | boolean | **default yes**; section 5 |
| `print_on_quote` | boolean | quotes only; default no |
| `position`, archive columns | | |

**`crm.custom_field_options`**: `definition_id`, `key` (fixed), three names, `position`, `archived_at`.

**Limits per company and object**: 30 active fields, of which 5 on several lines; 100 including archived ones; 50 active options per list; 10 fields printed on a quote. They keep forms usable, requests small and audit events under their 8 KB limit.

**One source for the limits (TD-116, D-46).** The values live in one server class, `CustomFieldLimits`, with one set per object type. Every server rule reads it. The definitions endpoint returns the limits, and the web app uses those, never its own numbers. They are not a customer setting in V1: raising one also means checking the body limit and the audit event size, and a test fails if the largest allowed record no longer fits in either. No database constraint contains a limit.

## 3. Permissions, scope, audit
- `crm.custom_fields.manage`: TenantAdmin only. Definitions are readable by anyone who may read the object.
- **No permission per field in V1.** Who may see or change the record may see or change its custom fields. The settings screen says so, so that nobody hides a confidential value there.
- Definitions, options and sets are company-owned tables (shared §1). A definition id or key of another company answers like an unknown one.

**Audit.** `crm.custom_field.created/updated/archived/restored/reordered`, `crm.custom_field_option.added/renamed/archived/restored`, with names in clear.
Values appear in the normal event of the record, as `customFields.<key>`:

| Field | In the audit event |
|---|---|
| marked personal, or any text field | "changed", without the value |
| other types, not personal | value before and after; an amount as one text, `1200.00 MAD`, because the audit writer accepts simple values only |

The existing safety net on field names (e-mail, phone, `cin`, passwords) also applies, whatever the administrator chose. Values never go to logs, URLs or error messages; keys may.

## 4. API contract

| Method and path | Permission |
|---|---|
| `GET /crm/custom-fields/{objectType}?archived=` | read of the object; ordered definitions, options, `version`, `schemaVersion`, `limits` |
| `POST /crm/custom-fields/{objectType}` | manage; `alsoFor` creates the same field, with the same key, on other objects in one transaction |
| `PUT /crm/custom-fields/{objectType}/{id}` | manage; names, required, default, personal, print, longer length, more decimals, options |
| `PUT /crm/custom-fields/{objectType}/order` | manage |
| `POST /crm/custom-fields/{objectType}/{id}/archive`, `/restore` | manage |

All writes carry the set's `version`; a stale one answers 409 `stale-version`.

**Values in the seven objects.** Detail responses, `POST` and `PUT` gain two members:
```json
{
  "customFieldsVersion": 7,
  "customFields": {
    "date_livraison": "2027-03-15",
    "budget": { "amount": "1200.00", "currency": "MAD" },
    "zone": null
  }
}
```

- **OpenAPI (TD-111).** The definitions are data, so the contract stays the same for every company: `customFields` is an object whose values are string, boolean, amount or null (`CustomFieldValue`). The generated TypeScript type is a dictionary of `CustomFieldValue`. The exact type comes at run time from the definitions, and one shared parser turns it into a typed value. The drift check in CI is not affected by what a customer configures.
- Responses contain every active field, `null` when empty. Lists do not contain custom values in V1.
- `PUT` needs every active key, like every other member (shared §6). `POST` may leave keys out; the default value then applies. An explicit `null` means empty.
- **An unknown or archived key is refused** with 400 `crm.custom_fields.unknown`. This differs on purpose from built-in members, which are ignored: here the caller would believe that the value was saved.
- **The definitions changed between reading and saving (TD-112).** `customFieldsVersion` must equal the current `schema_version`; otherwise 409 `custom-fields-changed`, before any other check of the values. It is required on `PUT`, and optional on `POST` for scripts. The form reloads the definitions, keeps what the user typed, marks what is new or gone, and asks to save again.
- **Values of archived fields** are not returned, and the server keeps them untouched on `PUT`.
- Error paths are stable: `customFields.date_livraison`, `customFields.budget.amount`, `account.customFields.zone` in a conversion. They use the key, never the name.
- The body limit of these endpoints becomes 128 KB (TD-03); quotes keep 256 KB.

**CLI and MCP (ADR-0012, ADR-0013).** Nothing here is reserved for the web app. The endpoints call application services that hold the permissions, company scope, validation and audit; later CLI commands and MCP tools call the same ones. A client can first read the definitions, with their keys, types, names and limits, and then build valid values without knowing the company's fields in advance. Exposing the definitions or values through MCP follows ADR-0012: read-only first, and never more than the user may see.

Errors: 409 `custom-fields-changed`, `stale-version`, `custom-field-limit`; 400 `crm.custom_fields.unknown`, `.option_retired`, `.name_in_use`, `.type_fixed`, and the usual validation errors.

## 5. State transitions and rules

### Life of a definition

| Change | Rule |
|---|---|
| Rename, translate, reorder | always; issued quotes keep the old name |
| Change the type | never. Archive the field and create another one. A conversion would guess, and could race with a user who is saving |
| Longer text, more decimals | allowed |
| Shorter text, fewer decimals | refused: existing values would become invalid |
| Rename or reorder an option | allowed; the key stays |
| Remove an option | archived: records keep it, shown as "retiré"; it can stay on save but not be chosen again |
| Make a field required | allowed. **Old records stay valid** until someone edits them; the form then asks for the value. The screen shows how many records have none |
| Remove a field | **archived, never deleted**: hidden everywhere, values kept; restoring brings them back |
| Mark as personal | always. The screen warns that earlier audit events may already contain values and cannot be edited (O-19) |
| Remove the personal mark | allowed after a confirmation; earlier audit events stay masked |

Nothing is ever deleted, and a key is never reused with another meaning. So a save that crosses a change of definition can at worst leave a retired option or a missing new value, which are normal cases.

**Names must be distinct.** A name may equal neither another active custom field nor a built-in field of the same object, in any language, ignoring case and accents. If a later version of the product adds a built-in field with the same name, nothing breaks: values are separate in the API and in CSV (`cf_` prefix), and the screen marks the custom field.

### Validation (TD-113)
One class, `CustomFieldRules`, used by the API, the CSV import and the conversion. The web form uses the same definitions, but only the server decides.

| Type | Rule |
|---|---|
| Text | shared §8 and D-39: single-line or multi-line rules, NFC, length in code points |
| Number | decimal string, at most the allowed decimals, absolute value below 1,000,000,000,000; JSON numbers refused; never rounded silently |
| Amount | amount and currency together, allowed currency (O-10), its number of decimals, zero or more |
| Date | real calendar date, years 1900 to 2199 |
| Yes/no | JSON boolean |
| List | active option, or the retired one already stored |

**Required** is checked when a user creates or edits a record. For quotes it is checked **at issue** (`quote-not-ready`), so that an incomplete draft can be saved. It is not checked by actions such as archive, stage move, task completion or acceptance, nor by the ERP sync.
**Default values** apply to new records only. Existing records and customers created by the sync stay empty.

### Lead conversion (TD-114)
Nothing is lost silently.
1. A lead's value is copied to the customer, contact or opportunity **created** by the conversion when that object has an active field with the **same key and type**, the value fits, and a personal field goes to a personal field. "Also add to…" at creation gives the same key everywhere.
2. The convert page shows the target fields prefilled, and below them a list "Reste sur le prospect" with every value that has no target. The user can still type it elsewhere.
3. An existing customer or contact is never changed; the values stay on the lead.
4. The server applies the same rule when `customFields` is absent from a block of the request; explicit values win. The answer lists `customFieldsNotCopied` (keys only).
5. The converted lead keeps all its values and stays readable from the opportunity.
6. A required target field without a value → 400 on its path, and nothing is converted.

### Quotes (TD-115)
- **At issue** the values leave the draft column and are frozen with key, type, the three names, the option's names, order and print mark, in two snapshots: `custom_snapshot`, and `custom_personal_snapshot` for the personal and text fields. The immutability trigger (TD-62) covers both; the second may only be replaced by the erasure marker. Later changes to the definitions do not alter an issued quote. Values of archived fields still held by the draft are frozen too, marked as not shown, so that issuing loses nothing.
- **After issue a custom field cannot be edited**, like the rest of the quote. A correction needs a revision.
- **Print.** Fields marked "printed" appear in a block "Informations complémentaires" under the quote's header, in their order, with names in the document language. Empty fields are left out. A missing translation prints the French name; the settings checklist reports it before the first issue. Yes/no, dates and amounts follow the document language.
- **Copy and revision** start from the frozen values. Fields archived since then, and retired options, are not carried over; the answer lists them (`customFieldsNotCopied`), the editor shows a notice, and the original keeps them. New fields take their default.
- Custom amounts are never part of the totals. Mandatory document content must not be replaced by a custom field; the accountant validates the document (PP-18).

### Personal data
- **Safe default: a new field is personal**, whatever its type. The administrator removes the mark for fields such as "zone de livraison".
- **Erasure.** On a contact, a lead or a customer who is an individual, **all** custom values are cleared, personal or not, including those of archived fields. On linked opportunities, tasks, activities and draft quotes, the impact list shows personal and text values, and the approver clears or keeps each one, as for free text. On issued quotes: [privacy](20-privacy-and-retention.md) §5.
- **Export of a person's data** contains all custom values, with their names.
- **Sensitive data.** When a field is created, the screen asks the administrator not to create fields for sensitive information, such as health or religion, or for identity document numbers, without legal advice. The exact list of categories and the wording belong to the legal adviser (D-12). The product cannot detect them.

## 6. Data ownership
CRM owns the definitions and the values. The parts without tables are shared: value types, rules and audit handling in the Core packages, the form and display components in `web/packages/ui`. Another product can then use them with **its own tables**, as ADR-0002 requires. No accepted ADR has to change.

**Ready for quote lines (O-20, D-46).** Lines are not in V1, but adding them must stay a small change:
- `CustomFieldRules`, the value parser, the snapshot format and the form components work on a set of definitions and a set of values. None of them assumes one of the seven objects or a record of its own.
- A line would be a new object type with its own definitions and limits, `customFields` on each line of the request, and error paths such as `lines[2].customFields.date_livraison`.
- The migration would add one value to the list of object types, and to `quote_lines` one `custom_fields` column and the two snapshots. Existing data does not change, and issued quotes stay as they are.
- `custom_fields` on a line would be protected by the quote's `version`, as the line itself is.

**The ERP sync never reads or writes custom fields in V1.** The account port does not know the column; a sync leaves the values as they are.

CSV rules: [CSV](19-csv-import-export.md) §4, "Custom fields". Search text, dashboard and board do not use custom fields.

## 7. Migration plan
- `CrmFoundation`: sets, definitions, options, and `custom_fields` on accounts. Existing accounts get `{}`.
- Each later table is created with its column. `CrmQuotes` adds the two snapshots.
- No index on the column in V1, because nothing filters on it. No migration contains a definition.
- Rollback: dropping the column loses the values; after first real use, the rollback is a restore (PP-04).

## 8. Screens
- **Settings › Custom fields**: one tab per object; list with name, type, required, personal, printed; "up" and "down" buttons; archived fields in a separate list.
- **Field drawer**: name in three languages, type (fixed after creation, and the screen says so before saving), options of the type, "Also add to…", personal mark with a short explanation, preview of the field in each language.
- **Forms**: a section "Informations complémentaires" after the built-in fields. With more than eight fields it starts folded, except when it contains a required or invalid one; the heading shows how many fields are filled. Quick add of an activity shows only required fields and a link to the full form.
- **Detail pages**: the same section; empty fields hidden behind "show empty fields".
- **Controls**: one shared component per type. Yes/no is a choice "Oui / Non / Non renseigné", because a checkbox cannot show "not answered". An amount is a number with a currency list, grouped under one label.
- **Accessibility**: real labels, "required" in text, errors linked to fields and summarised on top with links that unfold the section.
- **Arabic**: section and labels mirrored; numbers, dates and amounts left to right; every name and value isolated, since a name may be in another language. A missing name falls back to French.
- **390 px**: one column, full-height drawer, sticky save button. 768 and 1440: two columns; text on several lines takes the full width.
- Names and values are always shown as text, never as HTML, and addresses are not turned into links.
- States: no field yet (administrators see "Add a field"), limit reached, definitions changed, retired option, stale version.

## 9. Edge cases
- An administrator adds a required field while a user fills in a form → 409 `custom-fields-changed`; the text is kept.
- Two administrators edit the same object's fields → the second gets 409.
- A default option is retired → the field loses its default, and the screen says so before confirming.
- French name entirely in Arabic letters or signs → the key becomes `champ_1`, `champ_2`, and so on.
- A name with HTML, or one starting with `=` → shown literally; neutralised in the CSV header.
- A custom field is archived while a CSV preview is open → commit answers 409 `import-outdated`.
- A field "Téléphone 2" not marked personal → its audit value is masked anyway by the safety net.
- A number, date, amount, yes/no or list field is marked personal after some quotes were issued → those quotes keep the value in the part that cannot be erased. The screen says so; this is one more reason for the "personal" default.
- A customer edited at the same time by the sync → 409, as today.
- 30 fields filled with the longest texts in Arabic → accepted within the body limit.
- A record holds a key without a definition (after a faulty restore, for example) → ignored on display, kept, reported in the log by key only.

## 10. Fixtures and acceptance tests
Fixtures: in Atlas Démo one field of each type on every object, one archived, one retired option, one without translation; a "Date de livraison" on quotes; in Oasis Démo a field with the same key and another type.

| ID | Scenario | Level |
|---|---|---|
| AT-M2-1101 | Create a date field on quotes and use it at once in a quote, without a restart | e2e |
| AT-M2-1102 | Each type: valid, invalid, limit values; error paths use the key | unit + integration |
| AT-M2-1103 | Two companies with the same key and different types: definitions, values, CSV and errors never mix; foreign definition id → 404 | integration |
| AT-M2-1104 | Every role: only `manage` changes definitions; denials audited | API-authz |
| AT-M2-1105 | Type or key change refused; shorter text refused; more decimals accepted | integration |
| AT-M2-1106 | Field made required: old record readable, archivable and movable; edit without the value → 400 | integration |
| AT-M2-1107 | Archive, save the record, restore → the value is still there | integration |
| AT-M2-1108 | Retired option: kept on save, refused when newly chosen | integration |
| AT-M2-1109 | Definitions change between read and save → 409, nothing written; a rename alone → 200 | integration |
| AT-M2-1110 | `PUT` with a missing key → 400; unknown key → 400; nothing lost | integration |
| AT-M2-1111 | Audit: personal and text values never present; other values before and after; 30 changed fields fit in one event | integration |
| AT-M2-1112 | Values absent from logs, problem responses and search text | integration |
| AT-M2-1113 | Conversion: same key copied; no target, unfit value and existing customer listed as not copied and still on the lead | integration |
| AT-M2-1114 | Issued quote unchanged after rename, archive and option change; raw update refused by the database | integration |
| AT-M2-1115 | Print in fr, en and ar; missing translation in French; empty and unmarked fields absent; totals unchanged by a custom amount | e2e |
| AT-M2-1116 | Copy and revision: active values carried over, others listed | integration |
| AT-M2-1117 | Sync creates and updates a customer: custom values untouched, required field not enforced | integration |
| AT-M2-1118 | Erasure clears all custom values of the person's records, archived fields included; personal snapshot erasable alone (with P2) | integration |
| AT-M2-1119 | Contract: `crm.v1.json` identical before and after a customer defines fields; every table with the column is registered as a personal data holder | architecture |
| AT-M2-1120 | Form with 30 fields: keyboard only, error summary, fr and ar, three widths, axe | e2e |
| AT-M2-1121 | Limits: the API returns them; each one is refused at limit + 1; the largest allowed record fits the body limit and one audit event | integration |
| AT-M2-1122 | Rules, parser and snapshot run with an object type that exists only in the test, with values nested in a list: no change to the shared code is needed (readiness for lines) | unit |

CSV cases: AT-M2-913 to 916.

## 11. Decisions

| # | Question | Decision of the owner (D-46) |
|---|---|---|
| **O-20** | Custom fields on quote **lines** too? | After V1. The design must allow them without a major change (section 6). Fields on the quote itself, printed ones included, are in V1 |
| **O-21** | If time runs short, may some custom field work wait? | Yes, in this order: global search, then custom fields on tasks and activities, then custom fields in CSV files. Customers, contacts, leads, opportunities and quotes keep them |

**Where each requirement of D-46 is met**

| Requirement | Section |
|---|---|
| Stable technical identifiers | 2: `id` and `key`, never changed or reused |
| Names in fr, en, ar; order; default; required | 2, 5 |
| Server-side validation | 5, TD-113 |
| Company isolation and object permissions | 2, 3 |
| Audit of definitions and values | 3. Every change of a value is recorded. For personal and text fields the event says that the field changed, without the value, as the privacy rules require (D-42) |
| REST, later CLI and MCP | 4 |
| Issued quotes keep definitions and values | 5, TD-115 |
| Limits not spread through the code | 2, TD-116 |

**For the legal adviser (D-12):** sensitive categories and the warning text; whether clearing all custom values is right in every erasure.

**Changes to accepted architecture decisions:** none needed.
