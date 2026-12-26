# Contacts

Status: **Validated by the product owner on 2026-12-26 (D-41): O-01 to O-16 as recommended.** O-07, O-08 and O-13 still need confirmation from the accountant and the legal adviser.

## 1. Scope and non-goals
Implements "contacts" of `products/CRM.md`: the people who work at a customer.

Not included: a contact shared by several customers; contacts without a customer (they are leads); ERP contact sync (M1 syncs customers only); e-mail campaigns and marketing consent.

## 2. Domain entities
`crm.contacts`. The field list is a proposal for the owner (**O-03**).

| Field | Type | Rules |
|---|---|---|
| `account_id` | uuid | required, same company |
| `last_name` | varchar(100) | required |
| `first_name` | varchar(100) | optional |
| `job_title` | varchar(100) | optional |
| `email` | varchar(254) | optional, account e-mail rule |
| `phone`, `mobile` | varchar(30) | optional |
| `is_primary` | boolean | at most one non-archived primary contact per account |
| `processing_restricted_at`, `marketing_objection_at` | timestamptz | privacy marks ([privacy](20-privacy-and-retention.md) §5) |
| `anonymised_at` | timestamptz | set by an erasure, never cleared |
| shared | | `version`, archive columns, `search_text` (names, e-mail, digits of phones), created/updated |

E-mail is **not** unique: families and offices share addresses. The form warns when another contact of the company has the same e-mail.

There is no built-in free-text field on a contact. Remarks go into activities, where they have an author and a date.

`custom_fields`: [custom fields](21-custom-fields.md). An administrator can add a text field here; its content is masked in the audit trail and cleared by an erasure, like every custom value of a contact.

## 3. Permissions, scope, audit
`crm.contacts.read/create/update/archive`. Writes follow the owner of the account. Erasure and privacy marks need the `crm.privacy.*` permissions.
Audit: `crm.contact.created/updated/archived/restored/anonymised`. All identity fields are `Personal`.

## 4. API contract

| Method and path | Permission |
|---|---|
| `GET /crm/contacts?search=&accountId=&archived=&sort=` | read; sort `lastName`, `updatedAt` |
| `GET /crm/contacts/{id}` | read |
| `POST /crm/contacts` | create |
| `PUT /crm/contacts/{id}` | update |
| `POST /crm/contacts/{id}/archive`, `/restore` | archive |

There is no direct "anonymise" action: an erasure always goes through a privacy request or an approved retention proposal, so that a person decides and the reason is recorded.

Setting `isPrimary: true` removes the flag from the previous primary contact in the same transaction, with its own audit event.
The create and update responses add `emailInUse: true|false`, which drives the duplicate warning.

## 5. State transitions

| From | To | Who |
|---|---|---|
| active | archived, and back | archive permission; the account must not be archived for a restore |
| active or archived | anonymised (final) | privacy request or retention proposal, approved by a person |

**Anonymisation** empties every identity field, sets the last name to a fixed marker shown translated in the interface, recomputes `search_text`, removes the primary flag and archives the contact. Links to opportunities, quotes and activities stay, so the business history holds. What happens to texts typed elsewhere, issued quotes, backups and every other copy is in [privacy](20-privacy-and-retention.md) §5.

**Retention.** A contact of an active customer is kept for the relationship; a former one is proposed for anonymisation after 3 years (provisional, D-42).

## 6. Data ownership
CRM owns the table. Nothing is read from an ERP in V1. Contact data also appears in idempotency records (24 h) and import previews ([CSV](19-csv-import-export.md)); both need the purge of shared §5.

## 7. Migration plan
Migration `CrmContacts`: table, composite foreign key to `accounts`, partial unique index `(company_id, account_id) WHERE is_primary AND archived_at IS NULL`, indexes on `(company_id, account_id)`, `(company_id, last_name)`, and search. Upgrade: new table, no data. Rollback: drop the table.

## 8. Screens
- **Contacts list**: name, customer, job title, e-mail, phone. Cards at 390 px with call and e-mail buttons.
- **Create/edit drawer**, with a customer picker (fixed when opened from a customer).
- **Detail drawer**: details, recent activities, open tasks.
- **Contacts tab** on the customer page, primary contact first.
- "Start a privacy request" for administrators; restriction banner and marketing-objection badge.
- A short notice near the form: enter only what is needed for the business relationship. Legal wording to be confirmed (D-12).

## 9. Edge cases
- Two users set two primary contacts at once: the unique index decides; the loser gets 409 `stale-version` and reloads.
- The account changes on update: allowed. Old activities keep the customer they were recorded for.
- A contact of an archived account: readable, not writable.
- Name order in Arabic: stored as two fields, shown as first name then last name in all languages.
- An import and a user create the same person: both are kept; the warning helps, nothing merges.

## 10. Fixtures and acceptance tests
Fixtures: six contacts with invented names, addresses under `demo.alias.example`, obviously fictional phone numbers; one Arabic name; one name with a joiner character.

| ID | Scenario | Level |
|---|---|---|
| AT-M2-201 | Create, read, list by account; response matches OpenAPI | integration |
| AT-M2-202 | Create under another company's account → 400, nothing written; composite key refuses the raw row | integration |
| AT-M2-203 | Concurrent primary contacts → exactly one | integration |
| AT-M2-204 | SalesRep writes a contact of a colleague's account → 403; of an unowned account → allowed | API-authz |
| AT-M2-205 | Contact holder: no identity value left in the contact row, search or audit; links kept; second run changes nothing (delivered with P2) | integration |
| AT-M2-206 | Validation rules, including code-point lengths and invisible characters | unit |
| AT-M2-207 | Create from the customer page, in Arabic at 390 px | e2e |

## 11. Open decisions
- **O-03**: decided (D-41).
- **O-13**: provisional answers given by D-42; the remaining legal questions are listed in [privacy](20-privacy-and-retention.md) §11.
