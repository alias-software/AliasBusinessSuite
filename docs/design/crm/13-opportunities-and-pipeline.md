# Opportunities, pipeline and stage history

Status: **Validated by the product owner on 2026-12-26 (D-41): O-01 to O-16 as recommended.** O-07, O-08 and O-13 still need confirmation from the accountant and the legal adviser.

## 1. Scope and non-goals
Implements "opportunities, pipeline" and the scenario "pipeline stage history and permissions verified". `docs/product/CRM-V1-INPUTS.md` adds "configurable sales pipeline stages".

Not included: several pipelines per company; win probability and weighted forecast ("advanced forecasting" is out of scope); competitors; products on the opportunity.

## 2. Domain entities

**`crm.pipelines`**: one row per company: `id`, `company_id` (unique), `version`. It carries the version of the whole stage list.

**`crm.pipeline_stages`**

| Field | Type | Rules |
|---|---|---|
| `pipeline_id` | uuid | composite key |
| `name` | varchar(60) | required, unique in the pipeline without case |
| `kind` | enum | `open`, `won`, `lost` |
| `position` | integer | order of open stages |
| `archived_at` | timestamptz | set when a used stage is removed |

Invariants: 1 to 10 open stages, exactly one `won`, exactly one `lost`. Kind never changes after creation.

**`crm.opportunities`** (field list: **O-03**)

| Field | Type | Rules |
|---|---|---|
| `title` | varchar(200) | required, at least 2 characters |
| `account_id` | uuid | required |
| `contact_id` | uuid | optional, must belong to the account |
| `owner_id` | uuid | creator by default |
| `amount`, `currency` | numeric(19,4), char(3) | both or neither; ≥ 0; at most 2 decimals; allowed currency (O-10) |
| `expected_close_date` | date | optional |
| `stage_id` | uuid | required |
| `status` | enum | `open`, `won`, `lost`; always equals the kind of the stage |
| `stage_entered_at`, `closed_at` | timestamptz | server-managed; `closed_at` set when not open |
| `lost_reason` | varchar(500) | required when lost |
| `description` | varchar(2000) | optional |
| `source_lead_id` | uuid | set by conversion only, unique |
| `custom_fields` | jsonb | [custom fields](21-custom-fields.md); a required one is not checked by a stage move |
| shared | | `version`, archive columns, `search_text`, created/updated |

**`crm.opportunity_stage_history`**, append-only: `opportunity_id`, `from_stage_id` (null for the first row), `to_stage_id`, both stage names as they were, `changed_at`, `changed_by`. The runtime role gets `SELECT` and `INSERT` only.

## 3. Permissions, scope, audit
`crm.opportunities.read/create/update/archive`, `crm.pipeline.manage`. Reading the stages needs `crm.opportunities.read`. Reopening a won or lost opportunity also needs `crm.records.manage_all`.
Audit: `crm.opportunity.created/updated/stage_changed/won/lost/reopened/archived/restored`, `crm.pipeline.updated`.

History and audit are different things: history is business data that every reader of the opportunity sees; audit is the protected trail. Both are written in the same transaction.

## 4. API contract

| Method and path | Permission |
|---|---|
| `GET /crm/opportunities?search=&stageId=&status=&accountId=&ownerId=&closeFrom=&closeTo=&archived=&sort=` | read; sort `-updatedAt`, `title`, `amount`, `expectedCloseDate` |
| `GET /crm/opportunities/board?ownerId=&limit=` | read; for each open stage: count, totals per currency, first `limit` (≤ 50) cards |
| `GET /crm/opportunities/{id}`, `/{id}/stage-history` | read (history paged) |
| `POST /crm/opportunities`, `PUT /crm/opportunities/{id}` | create, update; `stageId` allowed on create only |
| `POST /crm/opportunities/{id}/move` | update; `{ version, stageId, lostReason? }` |
| `POST /crm/opportunities/{id}/archive`, `/restore` | archive |
| `GET /crm/pipeline` | opportunities read |
| `PUT /crm/pipeline` | pipeline manage; the full ordered list + `version` |

Errors: 409 `stale-version`, `invalid-transition`, `record-in-use` (a removed stage still has open opportunities; `count` included), `pipeline-not-configured`; 400 on `lostReason` when missing. Sorting by `amount` groups by currency first, because amounts in different currencies cannot be compared.

## 5. State transitions

| From | To | Who |
|---|---|---|
| any open stage | any other open stage, forwards or backwards | write rule |
| open | won | write rule |
| open | lost, with a reason | write rule |
| won or lost | an open stage | write rule + `manage_all` |
| won ↔ lost | not allowed directly; reopen first | — |

Moving to the current stage changes nothing and writes no history. **The move is the only code path that changes a stage** (**TD-40**); a unit of work without a matching history row fails a test. An accepted quote does not win the opportunity automatically: the screen proposes it.

**Changing the pipeline.** Rename: history keeps the old name. Reorder: no history. Remove: deleted if never used, archived if it appears in history, refused while an open opportunity is in it. Two managers editing at once → 409.

## 6. Data ownership
CRM owns the four tables. Nothing comes from an ERP. Default stages are created by `db setup-company` (TD-01).

## 7. Migration plan
Migration `CrmPipelineOpportunities`: four tables, composite keys, check constraints (status and closing fields, amount with currency), partial unique indexes for the `won` and `lost` stage, and the grants above. Indexes: `(company_id, stage_id, updated_at)`, `(company_id, account_id)`, `(company_id, owner_id)`, `(company_id, expected_close_date)`, search; history on `(company_id, opportunity_id, changed_at)`. Upgrade: no data; run `db setup-company` afterwards. Rollback: drop in reverse order.

## 8. Screens
- **Board**: one column per open stage with count and totals per currency. Each card has a "Move to…" menu. **No drag and drop in V1**: a menu works with a keyboard and on a phone, and needs no library. At 768 px the columns scroll horizontally in a labelled region. At 390 px one stage shows at a time, with a stage selector.
- **List** view of the same data; the choice is remembered per user.
- **Opportunity page**: details, stage bar, stage history, quotes, tasks, activities.
- **Create/edit drawer**; **lost dialog** with reason.
- **Settings › Pipeline**: ordered list with "up" and "down" buttons, add, rename, remove.
- In Arabic the board runs from right to left.

## 9. Edge cases
- A stage is removed while a move to it is in progress: the foreign key and the archived check refuse the move → 409.
- An amount without a currency or the reverse → 400.
- The contact is moved to another customer afterwards: the opportunity keeps it, and an edit asks for a valid contact.
- 100,000 opportunities: the board query must stay within the target. Counts and cards are separate queries.
- The last open stage cannot be removed.
- Archiving a won opportunity removes it from the dashboard; the confirmation says so.

## 10. Fixtures and acceptance tests
Fixtures: the default stages, twelve opportunities over all stages in MAD and EUR, two owners, one without an amount, and history with a backward move.

| ID | Scenario | Level |
|---|---|---|
| AT-M2-401 | Create → one history row; three moves → four rows with correct names, users and order | integration |
| AT-M2-402 | Two parallel moves → one 200, one 409, exactly one new history row | integration |
| AT-M2-403 | Runtime role cannot update or delete history | integration |
| AT-M2-404 | Transition table for each role, including reopen | API-authz |
| AT-M2-405 | Lost without a reason → 400; status always matches the stage kind (database constraint tested) | integration |
| AT-M2-406 | Pipeline edits: rename keeps history, remove used, remove occupied → 409, two editors → 409 | integration |
| AT-M2-407 | Board counts and totals equal the list with the same filters; two currencies never added | integration |
| AT-M2-408 | Stage or contact of another company → 400 | integration |
| AT-M2-409 | Move a card with the keyboard at 1440 and by touch at 390, fr and ar | e2e |
| AT-M2-410 | Board and list p95 under 500 ms on the baseline volume | performance |

## 11. Open decisions
**O-06**: default stage names. **O-03**: field list. **O-10**: currencies.
