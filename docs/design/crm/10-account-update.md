# Account update and archive

Status: **Validated by the product owner on 2026-12-26 (D-41): O-01 to O-16 as recommended.** O-07, O-08 and O-13 still need confirmation from the accountant and the legal adviser.

## 1. Scope and non-goals
Implements "Accounts" of `products/CRM.md`. M1 delivered create, read, list and ERP upsert. This adds update, archive, restore, an owner, and the customer page that later features fill.

Not included: address, RC, IF, Patente, credit terms (deferred by D-10); merging duplicate accounts; linking an existing account to an ERP customer by hand (T06a backlog).

## 2. Domain entities
`crm.accounts` keeps its M1 fields and rules (M1 §3, `AccountRules`). New columns:

| Field | Type | Rules |
|---|---|---|
| `owner_id` | uuid, optional | member of the company; null for ERP-created accounts |
| `version` | integer | shared §6 |
| `archived_at`, `archived_by` | timestamptz, uuid | both set or both null |
| `search_text` | text | name, code, ICE, city |
| `processing_restricted_at`, `marketing_objection_at`, `anonymised_at` | timestamptz | privacy marks, for customers who are individuals ([privacy](20-privacy-and-retention.md) §5) |
| `custom_fields` | jsonb | [custom fields](21-custom-fields.md); never touched by the ERP sync |

`source` is not editable. The code is compared without case (**D-40**, separate task, prerequisite).

**Fields managed by the ERP (O-05).** For an account linked to an ERP customer, the connection profile says which fields the ERP owns (ADR-0007). Recommended: those fields are read-only in the CRM. Otherwise a user's change would silently disappear at the next sync. ADR-0007 already lets the ERP value win; this rule only prevents the lost edit and does not change the ADR.

## 3. Permissions, scope, audit
`crm.accounts.update`, `crm.accounts.archive`; write rule of shared §3.
Audit: `crm.account.updated`, `crm.account.archived`, `crm.account.restored`, `crm.account.owner_changed`. The first name is the one the sync already uses, with actor `system:connect`.

## 4. API contract

| Method and path | Permission | Notes |
|---|---|---|
| `PUT /crm/accounts/{id}` | `crm.accounts.update` | all M1 writable fields + `ownerId` + `version` → 200 account |
| `POST /crm/accounts/{id}/archive`, `/restore` | `crm.accounts.archive` | `{ version }` |
| `GET /crm/accounts` | as M1 | adds `ownerId`, `source`, `archived`, `sort` = `name`, `code`, `updatedAt` |

- The account response gains `owner`, `version`, `archivedAt` and `erpManagedFields` (list of field names, empty without a link). These are additive changes.
- Create accepts `ownerId`.

Errors: 409 `duplicate-code` (M1), `stale-version`, `record-archived`, `record-in-use`; 400 `crm.accounts.erp_managed_field` on a field owned by the ERP whose value differs from the stored one.

## 5. State transitions

| From | To | Condition |
|---|---|---|
| active | archived | no open opportunity, no draft quote, no issued quote awaiting an answer; else 409 `record-in-use` with the counts the user may read |
| archived | active | none |

An archived account still receives ERP updates on ERP-owned fields; the sync never restores it. An anonymised or restricted account is different: the sync skips it, otherwise the erased data would come back.

## 6. Data ownership
CRM owns the account. Connect owns the link. The CRM learns which fields are ERP-managed through a new read-only port in `Alias.Connect.Abstractions`, `IErpFieldOwnership.OwnedFields(accountIds)` (**TD-20**). It never reads `connect` tables. Without Connect or a link, the answer is "none", so the CRM stays usable with no ERP. No Sage field mapping is assumed here: the mock profile defines synthetic ownership.

## 7. Migration plan
Migration `CrmFoundation`, after the D-40 migration:
1. Add the columns of section 2 and the three definition tables of [custom fields](21-custom-fields.md). Existing rows: version 1, owner null, `search_text` backfilled in SQL with `lower`, `normalize(…, NFKD)` and mark removal.
2. Indexes: `(company_id, owner_id)`, partial index for non-archived rows on `(company_id, name)`, trigram index (TD-08).

Rollback: drop the columns; owners and archive marks are lost, M1 data is intact.

## 8. Screens
- **Edit drawer** from the customer page: the create form, prefilled. ERP-managed fields are shown read-only with a lock icon and "Géré par l'ERP".
- **Customer page**: the M1 detail drawer becomes a page with tabs: Details, Contacts, Opportunities, Quotes, Tasks, Activities. A tab appears only when its module exists and the user may read it. At 390 px the tabs become a section list.
- **Archive** confirmation dialog, which lists what blocks it.
- States, languages and widths: shared §11.

## 9. Edge cases
- The code is changed only in letter case (`cli-1` → `CLI-1`): allowed on the same account.
- An M1 account breaks the later character rules: the form shows the server's field error, and the user corrects it.
- A sync updates the account while a user edits it: the user gets 409, reloads and sees the ERP values.
- The link is removed: the fields become editable again.
- Owner disabled or removed: the name stays visible; the account behaves as owned until reassigned.

## 10. Fixtures and acceptance tests
Fixtures: M1 seed accounts plus one linked to the mock ERP with two ERP-owned fields, one unowned, one archived. All `(démo)`.

| ID | Scenario | Level |
|---|---|---|
| AT-M2-101 | Update every field → 200, new version, audit with changed fields only | integration |
| AT-M2-102 | Update to another account's code, also in different case → 409 `duplicate-code` | integration |
| AT-M2-103 | Change an ERP-managed field → 400 on that field; change an ALIAS-owned field → 200, and the next sync keeps it | integration |
| AT-M2-104 | Sync between load and save → 409 for the user | integration |
| AT-M2-105 | Archive blocked by an open opportunity or pending quote → 409; allowed after closing | integration |
| AT-M2-106 | Edit, stale version, reload, save; fr and ar | e2e |

## 11. Open decisions
O-05 (ERP-managed fields), O-01 (owner rule), O-12 (archive). No other.
