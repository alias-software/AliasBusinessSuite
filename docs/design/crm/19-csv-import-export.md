# CSV import and export

Status: **Validated by the product owner on 2026-12-26 (D-41): O-01 to O-16 as recommended.** O-07, O-08 and O-13 still need confirmation from the accountant and the legal adviser.

## 1. Scope and non-goals
Implements "CSV import/export" of `products/CRM.md`.

| | Import | Export |
|---|---|---|
| Customers, contacts, leads | yes | yes |
| Opportunities, quote headers | no | yes |
| Tasks, activities | no | no |

Not included: native Excel files (`CRM-V1-INPUTS.md` asks for "Excel/CSV"; see **O-14**); updating existing records by import; free column mapping; scheduled files; import from an ERP (that is Connect).

## 2. Domain entities

**`crm.import_batches`**: `object_type`, `status`, `file_name` (varchar 200, display only), encoding, separator, counts (`total`, `valid`, `invalid`, `duplicate`), `created_by`, `created_at`, `expires_at`, `committed_at`, `version`.

**`crm.import_chunks`**: `batch_id`, `position`, `rows` jsonb. Each holds up to 500 parsed rows with their errors (**TD-90**). At most 20 chunks per file, so removing them needs no bulk SQL.

The original file is never stored. Row contents are personal data: the chunks are deleted at commit, at discard, or after 24 hours. Every new upload also removes the company's expired chunks, so the rule does not depend on the future job runner.

**Limits** (configurable downwards): 5 MB; 10,000 data rows; 80 columns (built-in and custom, amounts take two); 10,000 characters per cell; one open batch per user and object type. The provisional pilot P1 has 30,000 contacts, which means three files. The row limit is confirmed by AT-M2-912 and lowered if the commit is too slow.

## 3. Permissions, scope, audit
- `crm.data.import` **and** the create permission of the object, checked at upload and again at commit.
- `crm.data.export` **and** the read permission of the object.
- A batch is visible only to its creator; others get 404.
- A `companyId` column is ignored like any unknown column. Switching company makes the batch 404.

Audit: `crm.import.uploaded`, `crm.import.committed`, `crm.import.discarded` (type and counts, no file content), plus one normal `crm.<object>.created` per record. `crm.export.created` with object, filter names, and row count, **committed before the first byte is sent**. The search term is masked.

## 4. API contract

| Method and path | Notes |
|---|---|
| `GET /crm/imports/templates/{objectType}?lang=` | header row only |
| `POST /crm/imports?objectType=&encoding=&separator=&decimalSeparator=` | body `text/csv`; 201 batch with counts |
| `GET /crm/imports/{id}` | status and counts |
| `GET /crm/imports/{id}/rows?filter=all\|invalid\|duplicate&page=&pageSize=` | row number, values, errors |
| `POST /crm/imports/{id}/commit` | `{ version }` |
| `POST /crm/imports/{id}/discard` | `{ version }` |
| `POST /crm/exports` | `{ objectType, filters, language }` → `text/csv` |

- The upload accepts an `Idempotency-Key`; its fingerprint is the SHA-256 of the raw body (shared §13).
- Export is a `POST` so that it needs the antiforgery token and keeps filters out of URLs. It is not replayable.
- Rate limits per user: 20 uploads and 10 exports per hour (configurable).

Errors: 413 `file-too-large`; 400 with `csv.encoding`, `csv.separator`, `csv.malformed` (line number in `params`), `csv.no_header`, `csv.missing_column`, `csv.duplicate_column`, `csv.too_many_rows`, `csv.too_many_columns`; 409 `import-outdated`, `invalid-transition`; 400 `crm.exports.too_large` above 100,000 rows, asking for a narrower filter.

### Reading the file
- **Parser**: own strict RFC 4180 parser (**TD-91**): quotes, doubled quotes, line breaks inside quotes, any line ending. Small, fully testable, no dependency.
- **Encoding**: UTF-8 first, strictly. If it fails, the user chooses Windows-1252 or Windows-1256 instead of the system guessing, because a wrong guess corrupts names silently. Null characters are refused.
- **Separator**: `;`, `,` or tab, detected from the header, can be overridden.
- **Columns**: technical names, or the labels of the French, English or Arabic template, without case or accents. Unknown columns are listed in the preview and ignored.
- **Content**: the same rules classes as the API (shared §8). A cell is always text: no formula is evaluated and no date guessed.
- Type is checked by content (valid text, header), not by the file name.

Contacts refer to their customer by `account_code` (without case) or `account_id`. `owner_email` may name a member of the company; any other address gives the same error, whether or not that user exists elsewhere.

### Custom fields
[Custom fields](21-custom-fields.md) of the active company are ordinary columns, in the template, the import and the export.
- **Header**: `cf_<key>`, or the field's name in French, English or Arabic. No built-in column starts with `cf_`. If a name also belongs to a built-in column, the built-in one wins and the preview says so; `cf_<key>` always works. The export uses names, and `cf_<key>` for such a case. Headers are neutralised like text cells.
- **Amount**: two columns, `cf_<key>` and `cf_<key>_currency`. Because of this, a key ending in `_currency` is refused.
- **Number**: no thousands separator. The decimal sign, point or comma, is chosen at upload; the other one is an error, because `1,234` has two meanings.
- **Date**: `YYYY-MM-DD` or `DD/MM/YYYY`, nothing else. The preview shows how each date and number was understood.
- **Yes/no**: oui/non, yes/no, نعم/لا, true/false, 1/0. **List**: option key or name in any of the three languages.
- Missing column → default value. Empty cell → empty, and an error if the field is required.
- Archived fields are neither imported nor exported. If the definitions change after the preview, the commit answers 409 `import-outdated`.
- Issued quotes export their frozen values under the current definitions; values of fields archived since are left out.

### Duplicates

| Object | Treated as duplicate, not imported | Warning only |
|---|---|---|
| Customer | code exists in the company or earlier in the file | same ICE or same name |
| Contact | — | same e-mail or same name with the same customer |
| Lead | — | same e-mail |

### Writing the export
- UTF-8 with byte-order mark, `;` in French and Arabic, `,` in English, CRLF. Dates as `YYYY-MM-DD`, times in UTC, amounts as plain decimals with the currency in its own column.
- Same visibility function as the lists; archived records only on request.
- Anonymised and restricted contacts and leads are left out. Contact and lead files have a column for the marketing objection.
- Headers: attachment, `nosniff`, `no-store`.

**Formula neutralisation (TD-92).** A text cell gets a leading `'` when its first character is `=`, `+`, `-`, `@`, tab, carriage return, line feed, or a full-width variant of the first four. Every text cell is quoted. This follows OWASP's list of [trigger characters](https://community.owasp.org/attacks/CSV_Injection) and the ASVS 5.0 rule on the [leading single quote](https://cornucopia.owasp.org/taxonomy/asvs-5.0/01-encoding-and-sanitization/02-injection-prevention). OWASP also warns that Excel may drop such protection when a file is saved and reopened; this limit goes into the user guide. Phone numbers such as `+212…` therefore appear with an apostrophe. On import, a leading `'` followed by a trigger character is removed, so an exported file can be read back. Numbers and dates written by the server are not prefixed.

## 5. State transitions

| From | To | Who |
|---|---|---|
| — | `ready` | upload; file readable, even if rows have errors |
| `ready` | `committed` | creator; at least one valid row |
| `ready` | `discarded` | creator |
| `ready` | `expired` | 24 hours, computed |

**Commit** writes all rows shown as valid, or none, in one transaction (**TD-93**). Invalid and duplicate rows are skipped, as the preview announced. The rows are checked again first. If anything changed since the preview, for example a code now taken, the answer is 409 `import-outdated` and the preview is recalculated. The user is never surprised by a partial import. Committing twice returns 409, or the same answer with the same idempotency key.

The commit runs on its own server-side time limit (120 s), not the browser's connection.

## 6. Data ownership
CRM owns both tables and the imported records (source `manual`). Nothing reaches the ERP.

SECURITY.md asks to validate, quarantine and malware-scan uploads. Here the bytes are parsed at once as text, never stored, opened or served again. The proposal is that size, content and parser checks are enough for CSV, and that quarantine and scanning start with real file storage (GED). The quote logo is a different case, because it is stored and served again: see [quotes](16-quotes.md) §6 and O-18. **The `security-reviewer` must confirm this before implementation.**

## 7. Migration plan
Migration `CrmImports`: two tables, composite key from chunk to batch, index on `(company_id, expires_at)`. Rollback: drop both; imported records stay.

## 8. Screens
- **Import**, three steps: choose object and file (with template download); preview; result.
- **Preview**: counts, first rows, error table with row number, column and translated reason, filter by errors, ignored columns. "Import 482 rows, skip 18" states exactly what will happen. The error list can be downloaded, neutralised like an export.
- **Result** with a link to the list.
- **Export** button on lists, using the current filters; it shows the number of rows first and reminds the user that the file contains personal data.
- At 390 px, import is available but the preview shows errors as cards.
- States: uploading, analysing, encoding choice, empty file, all rows invalid, expired preview, outdated preview.
- Error counts are announced to screen readers; the table is keyboard-scrollable.

## 9. Edge cases
- The same code twice in one file: first row valid, later ones duplicates.
- Quoted line breaks: errors show the row number and the line in the file.
- Arabic headers, or a mix of languages, in one file: accepted if each is recognised.
- The user loses the import permission between preview and commit → 403.
- Two managers import the same customers in parallel: the second commit gets `import-outdated`.
- The connection drops during export: the audit event stays, although the file is incomplete.
- A trailing empty line is ignored; an empty row in the middle is an error.

## 10. Fixtures and acceptance tests
Fixtures: generated synthetic files: valid UTF-8, Windows-1252, Windows-1256, each separator, every error type, formula payloads that only display text, and 10,000 rows.

| ID | Scenario | Level |
|---|---|---|
| AT-M2-901 | Parser cases, including quotes, line breaks and malformed input | unit |
| AT-M2-902 | Encodings: correct names; invalid UTF-8 → `csv.encoding`, nothing stored | integration |
| AT-M2-903 | Limits: size, rows, columns, cell length, each just below and above | integration |
| AT-M2-904 | Preview writes no business record; errors have row and column | integration |
| AT-M2-905 | Commit: valid rows only, one audit event each, chunks deleted | integration |
| AT-M2-906 | Failure injected mid-commit → no record; code taken after preview → 409 | integration |
| AT-M2-907 | Isolation: foreign `account_id`, `account_code` and owner → row error; another user's or company's batch → 404 | API-authz |
| AT-M2-908 | Neutralisation for every trigger character and field; exported file imports back unchanged | unit + integration |
| AT-M2-909 | Export equals the list with the same filters; permissions; audit written first | integration |
| AT-M2-910 | Expired chunks removed by the next upload | integration |
| AT-M2-911 | Import with errors in fr and ar; export from a filtered list | e2e |
| AT-M2-912 | 10,000 rows, with 10 custom fields: commit time measured, under 60 s | performance |
| AT-M2-913 | Custom columns of each type, by key and by name in three languages; each error with row and column | integration |
| AT-M2-914 | Decimal sign and date formats: the wrong sign is an error, never another value | unit |
| AT-M2-915 | Export with custom fields imports back unchanged; names and values neutralised | integration |
| AT-M2-916 | Field archived or made required between preview and commit → 409 `import-outdated` | integration |

## 11. Open decisions
**O-14**: CSV only, and create only. **O-13**: legal view on exports.
