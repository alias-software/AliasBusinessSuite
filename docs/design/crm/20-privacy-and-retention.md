# Privacy and retention

Status: **Written from the owner's data protection requirements of 2026-12-26 (D-42).** It completes O-13. O-19 (section 11) decided as recommended, option A (D-44); the amendment of ADR-0006 still has to be written and approved.

> The periods and deadlines below are **provisional defaults**, approved for development and synthetic data only. They are not legal advice. Validation by the legal adviser (D-12) is mandatory before any real personal data.

## 1. Scope and non-goals
Implements sections 5 to 7 of D-42 for the CRM. It replaces the former plan item P1 (anonymisation of contacts).

### What is built when

| Part | Content | Needed for |
|---|---|---|
| **P1 Foundations** | restriction and objection marks on customers, contacts and leads; the register of personal data holders; the test that no personal field is forgotten | **CRM V1 now**: costly to add later |
| **P2 Privacy administration** | requests, identity check, approval, export of a person's data, correction, erasure, refusals, deadlines, recipients | before real data; useful in a demo, but does not block it |
| **P3 Retention** | periods, legal holds, exceptions, proposal lists | before real data |
| **P4 Every copy** | purge of technical tables, ERP protection, erasure journal, repeat after a restore | before real data |

A demonstration on synthetic data needs P1 only. **Real customer data needs all four parts and the gates of section 7 of `docs/REVIEW-GATES.md`.**

Not included: a public form for data subjects; automatic messages (no mail service yet); marketing campaigns and consent collection; a declaration to the CNDP (the customer's and ALIAS's legal work); the data of ALIAS users themselves, which belongs to Core.

## 2. Domain entities
All tables are company-owned (shared §1).

**On `crm.contacts`, `crm.leads` and `crm.accounts` (P1)**. A customer can be an individual, so the account needs the marks too.

| Field | Meaning |
|---|---|
| `processing_restricted_at` | processing is restricted; effect in section 5 |
| `marketing_objection_at` | the person refuses marketing |
| `anonymised_at` | erased; final |

**`crm.privacy_requests` (P2)**

| Field | Rules |
|---|---|
| `kind` | `access`, `export`, `rectification`, `erasure`, `restriction`, `marketing_objection` |
| `status` | section 5 |
| `requester_name`, `requester_contact` | needed to answer; cleared after closing (section 5) |
| `received_at`, `due_at` | the deadline is calculated from the company setting |
| `identity_method`, `identity_verified_at`, `identity_verified_by` | the method only (`known_contact`, `document_seen`, `other`). **No copy of an identity document is stored** |
| `assigned_to`, `decided_by`, `decided_at` | |
| `refusal_code`, `refusal_note` | required to refuse: `legal_retention`, `legal_hold`, `identity_not_verified`, `unfounded`, `other` |
| `completed_at`, `version`, created/updated | |

**`crm.privacy_request_subjects`**: the records found for the person (`contact`, `lead`, or `account` when the customer is an individual), with the result for each: `done`, `kept` with a reason, or `pending`. One person can be several records.

**`crm.privacy_recipients`**: who receives personal data from this company (for example "ERP", "accountant"). **`crm.privacy_notifications`**: for each request and recipient, `to_do`, `done` or `not_possible` with a reason.

**`crm.retention_policies` (P3)**: `category`, `period_months`, `is_enabled` (default **false**), and the provisional and confirmation fields used in [quotes](16-quotes.md) §5.

**`crm.legal_holds`**: a record or a whole category, `kind` (`legal_hold`, `justified_extension`), reason, `starts_at`, `review_at`, `released_at`, `released_by`.

**`crm.retention_proposals`**: the records whose period has ended, with category and end date; `open`, `approved`, `rejected`.

**`crm.erasure_journal` (P4)**: sequence number, company id, object type, object id, action, date, request or proposal id. **It contains no name, address or other content**, only the random identifier of a record that no longer says who it was.

## 3. Permissions, scope, audit

| Permission | TenantAdmin | Others |
|---|---|---|
| `crm.privacy.read` | yes | — |
| `crm.privacy.manage` (register, verify, search, prepare) | yes | — |
| `crm.privacy.approve` (decide, execute an erasure) | yes | — |
| `crm.privacy.configure` (periods, holds, recipients, deadlines) | yes | — |

They replace `crm.contacts.anonymise`. A company with its own data protection officer can get a dedicated role later without a code change.

**Company scope.** Requests, searches and erasures concern the active company, which is the legal entity the person has written to. The search never says whether the person exists in another company of the same tenant; the screen reminds the administrator to check their other companies.

**Audit.** `crm.privacy_request.created/verified/approved/refused/executed/completed/withdrawn`, `crm.personal_data.exported`, `crm.contact.anonymised`, `crm.lead.anonymised`, `crm.account.anonymised`, `crm.processing.restricted/released`, `crm.marketing_objection.recorded/withdrawn`, `crm.legal_hold.*`, `crm.retention_policy.*`, `crm.retention_proposal.*`.
Events hold ids, kinds, dates and codes. The requester's name and contact, the search terms and the free-text notes are masked. **Reading** a privacy request and exporting a person's data are audited, unlike ordinary reads.

## 4. API contract
Prefix `/api/v1/crm/privacy`. All writes follow shared §5 and §6.

| Method and path | Permission |
|---|---|
| `GET /requests?status=&kind=&overdue=`, `GET /requests/{id}` | read |
| `POST /requests`, `PUT /requests/{id}` | manage |
| `POST /requests/{id}/verify-identity`, `/withdraw` | manage |
| `POST /subject-search` `{ name, email, phone }` | manage; `POST`, so that personal data stays out of URLs and logs |
| `PUT /requests/{id}/subjects` | manage |
| `GET /requests/{id}/impact` | manage; what will be erased, kept and reviewed |
| `POST /requests/{id}/approve`, `/refuse`, `/execute` | approve |
| `POST /requests/{id}/export` | approve; returns the file |
| `PUT /requests/{id}/notifications/{recipientId}` | manage |
| `POST /restrictions`, `/restrictions/release`, `/objections`, `/objections/withdraw` | manage |
| `GET`, `PUT /retention-policies/{category}`; `/holds`; `/recipients`; `/settings` | configure |
| `POST /retention-proposals/refresh` (lists only, changes nothing) | manage |
| `POST /retention-proposals/approve`, `/reject` (selected ids) | approve |

Errors: 409 `identity-not-verified`, `legal-hold-active`, `impact-changed`, `invalid-transition`, `processing-restricted`; 400 `crm.privacy.refusal_reason_required`.

**Export of a person's data**: one JSON file and one readable page, with the contact or lead fields, linked activities and tasks, opportunities, quotes that name the person, marks, and all custom fields with their names. Texts about the person may also mention other people, so the approver reads the content before it is handed over. The file is not stored on the server.

## 5. State transitions and rules

### Requests

| From | To | Who | Condition |
|---|---|---|---|
| — | `received` | manage | |
| `received` | `verified` | manage | method recorded |
| `verified` | `approved`, `refused` | approve | refusal needs a code and a note |
| `received` | `refused` | approve | only `identity_not_verified` or `unfounded` |
| `approved` | `executing` | approve | human confirmation; for an erasure, the impact list as last displayed |
| `executing` | `completed` | system, or manage for the manual parts | every record has a result, temporary copies have expired, and notifications are answered |
| any open state | `withdrawn` | manage | not once `executing` |

- **Two steps, always a person.** Approving and executing an erasure are separate actions. If anything on the impact list changed in between, the answer is 409 `impact-changed`. By default the same administrator may do both, because a small company may have only one; a setting requires two different people (**TD-100**).
- **Deadlines** are a setting per kind of request, with a warning before and an "overdue" list. The owner gave no value. Proposed provisional value: **10 days** for every kind. A search summary of the [text of Law 09-08 on the CNDP site](https://www.cndp.ma/wp-content/uploads/2023/11/Loi-09-08-Fr.pdf) mentions ten clear days for rectification (Article 8); we could not read the text itself, so D-12 confirms it.
- **Requester's details** are cleared from the request some months after closing. Proposed provisional value: 12 months, to be confirmed (D-12). Kind, dates and result stay.

### Restriction and objection

| Mark | Effect |
|---|---|
| Restricted | removed from lists, search, pickers, dashboard and CSV export; visible by direct link and to privacy administrators, with a banner; every write answers 409 `processing-restricted`; no retention erasure while it lasts |
| Marketing objection | a badge on the record, a column in the contact and lead exports. The CRM sends no marketing, so it can only inform |

### Erasure (TD-101)
Erasing means **anonymising**: identity fields are emptied, the record keeps its id and links, so deals and quotes stay whole. One service does it for requests and for retention. It calls every registered **personal data holder**, a small interface implemented by each module, in one transaction. An architecture test fails when a field classified `Personal` belongs to no holder. Custom fields are defined by customers, so no build can check them one by one: the holder covers the whole column, and the test checks that every table with this column has it.

| Record | Effect |
|---|---|
| Contact | names, job title, e-mail and phones emptied; fixed marker as name; archived; no longer primary |
| Lead | the same, plus company name, city, description and reason; a converted lead is treated together with the contact it created |
| Customer who is an individual | name, code, ICE, e-mail, phone, city replaced or emptied; archived |

### Every other copy

| Copy | What happens |
|---|---|
| Search text | recomputed in the same transaction |
| Free text (activities, tasks, descriptions, notes) | no automatic cleaning: a program cannot tell who a sentence is about. The impact list shows every linked text; the approver chooses "clear" or "keep" for each, and cannot execute before all are answered |
| [Custom fields](21-custom-fields.md) | on the person's own records (contact, lead, individual customer): all cleared, archived fields included. On linked records: personal and text values are on the impact list, to clear or keep. On issued quotes: personal and text values are kept apart (`custom_personal_snapshot`) and can be erased alone; same provisional default as the contact's name |
| Issued quotes | customer data and amounts are kept as protected business history. The contact's name (`contact_snapshot`) can be erased alone; provisional default: kept, with the reason recorded |
| Audit trail | nothing to change by design: names, contact details and free text were never written in it (shared §4). The rest is **O-19** |
| Idempotency records (response bodies) | expire after 24 hours and are then purged. The request stays `executing` until this has happened |
| CSV previews | deleted within 24 hours; same rule |
| CSV files already downloaded | outside our reach. The impact list shows the exports made since the record was created, as a reminder |
| Connect dead letters | the Connect holder clears the stored content of the matching ERP record. Dead letters also get their own limited period |
| ERP links | kept: they contain ids only and are needed for the next row |
| Fields owned by the ERP | **the next sync would bring them back.** The CRM port skips an erased or restricted customer and counts it as skipped. The link must therefore not be deleted. The data in the ERP itself is not touched: the ERP is listed as a recipient, and the customer handles it there |
| Import of an old CSV file | can recreate the person as a new record. Nothing can detect this without keeping the erased data, so the guide warns about it |
| Server logs | contain no personal data by rule (`docs/SECURITY.md`); their own period belongs to operations |
| Backups | not modified. They expire (90 days, provisional); until then the journal below protects against their return |

### After a backup is restored (TD-102)
A restored database is older than some erasures, so it brings erased people back, and its own journal is missing the latest lines. The journal is therefore **also written outside the database**, in a protected location that is not part of the same backup.

1. When an erasure is executed, the line is written to the external journal first, then the database transaction commits. If the commit fails, the external line refers to an erasure that was approved anyway, so repeating it does no harm.
2. At every start, the host compares the last number of both journals. If the external one is ahead, or missing when it should exist, **the host refuses to serve requests**. This detects any restore, including one made by hand.
3. The operator runs `db reapply-erasures`: it first shows what it will do, asks for confirmation (PP-15 rules), and repeats the missing erasures through the same service. Records that do not exist in the backup are reported, not treated as errors.
4. Legal holds are respected as they were at the time of the approval: the journal contains only approved, executed erasures.
5. Journal lines are kept longer than the oldest backup, then deleted.

The journal holds random ids only. Its lines are linked by checksums, so that a changed or missing line is noticed.

### Retention (TD-103)

| Category | Provisional period (D-42) | Starts at | Proposed effect |
|---|---|---|---|
| Inactive prospects: leads `new` or `in_progress` | 3 years | last meaningful interaction | anonymise |
| Rejected leads: `disqualified` | 12 months | `disqualified_at` | anonymise |
| Contacts of active customers | the relationship | — | nothing |
| Former customer contacts | 3 years, longer if justified | end of the relationship | anonymise |
| Backups | 90 days | backup date | deleted by operations, not by the CRM |
| Accounting documents under mandatory retention | 10 years | to be confirmed | **nothing in the CRM** |

- **Meaningful interaction** (proposal, D-12): the latest of the creation date, a call, meeting, visit or e-mail activity, a stage change, or a quote issued or answered. Editing a field, a note, a task, an import or a sync does not count. It is calculated when the list is made, not stored.
- **End of the relationship** (proposal, D-12): the customer is archived, or the contact alone is archived. The CRM has no invoices, so it cannot know better.
- **The 10-year period applies only to accounting documents under mandatory retention.** The CRM holds none that we know of. It is never applied to contacts, leads or activities. Whether an issued quote falls under it is a question for the accountant; until then, issued quotes are simply never deleted.
- **Nothing runs by itself.** A policy is off by default. It can be switched on only once its value is confirmed. Even then the engine only **proposes** a list; a person approves it, and holds are checked again at execution. This follows the owner's rule that a human approves every permanent erasure.
- **Holds and exceptions.** An active hold blocks erasure, whether requested or proposed. A justified extension does the same with a review date, for one record or a category.
- The list is refreshed on demand. A nightly refresh comes with the job runner (PP-05).

## 6. Data ownership
CRM owns the tables above. Core and Connect own their copies and implement the holder interface for them; the CRM never writes their tables directly. The interface lives in the shared Core package, so later products can use it. Nothing is written to the ERP.

Roles under the law (who is controller, who is processor) depend on the deployment and are part of the compliance plan (C2).

## 7. Migration plan
- P1: fields in `CrmFoundation` (accounts), `CrmContacts` and `CrmLeads`; `disqualified_at` on leads.
- P2 to P4: migration `CrmPrivacy` (requests, subjects, recipients, notifications, policies, holds, proposals, journal), after `CrmImports`. Provisional periods come from the starter file and the `--starter` option ([quotes](16-quotes.md) §5), never from the migration.
- Rollback: drop the tables. After the first real erasure the external journal must be kept, or a restore could no longer be corrected.

## 8. Screens
- **Settings › Data protection**, visible with `crm.privacy.read`:
  - **Requests**: list with kind, status, days left; "Overdue" preset.
  - **Request page** in steps: identity, records found, impact, decision, execution, notifications.
  - **Impact**: three groups, "Erased", "Kept, and why", "To review by you".
  - **Retention**: categories with period, start rule, "Provisoire" mark, on/off; proposal list with selection.
  - **Holds** and **Recipients**.
- **Erasure dialog**: says that it is final and requires typing a confirmation word.
- **Contact and lead pages**: restriction banner, objection badge, and "Start a privacy request".
- States, fr/en/ar, right-to-left and 1440/768/390: shared §11. At 390 px the steps stack; tables become cards. Days left are shown as text, not only by colour.

## 9. Edge cases
- The same person is a contact of two customers and an old lead → all three can be attached to one request.
- Two people share an e-mail address → the search shows both; a person decides.
- A hold is added between approval and execution → 409 `legal-hold-active`.
- An erasure fails in one module → everything rolls back; the request stays `approved`.
- The external journal cannot be written → the erasure is refused; nothing changes.
- The erased customer is changed again in the ERP → skipped at every sync.
- A person asks for erasure and also objects to marketing → the objection mark disappears with the record. Remembering it would mean keeping data about the person (D-12).
- A user edits a contact while it is being erased → 409 `stale-version` for the user.
- The deadline falls on a holiday → no adjustment in V1; the rule is a question for D-12.

## 10. Fixtures and acceptance tests
Fixtures: an invented person present as lead, contact and in a dead letter; an individual customer linked to the mock ERP; an issued quote with a contact; records just before and after each period; one hold. All synthetic.

| ID | Scenario | Part | Level |
|---|---|---|---|
| AT-M2-1001 | Every `Personal` field belongs to a holder; adding one without a holder fails the build | P1 | architecture |
| AT-M2-1002 | Restricted record: absent from lists, search, pickers, dashboard, export; write → 409 | P1 | integration |
| AT-M2-1003 | Objection mark shown and exported | P1 | integration |
| AT-M2-1004 | State table × roles; only `approve` can execute; denials audited | P2 | API-authz |
| AT-M2-1005 | Erasure without verified identity or approval → 409, nothing changed | P2 | integration |
| AT-M2-1006 | After erasure and expiry, the invented values are found in **no table of the database**, except those listed as kept | P2, P4 | integration |
| AT-M2-1007 | Impact changed, or hold added, before execution → 409 | P2, P3 | integration |
| AT-M2-1008 | Failure injected in each holder → complete rollback | P2 | integration |
| AT-M2-1009 | Export contains all records of the person, none of another company; audited; not stored | P2 | integration |
| AT-M2-1010 | Refusal needs a code and note; deadline and overdue list are correct at the time-zone limit | P2 | integration |
| AT-M2-1011 | Audit of the whole flow contains no name, contact detail or search term | P2 | integration |
| AT-M2-1012 | Request of another company → 404; search reveals nothing about other companies | P2 | API-authz |
| AT-M2-1013 | Periods: one day before and after the limit, for each category; notes and edits do not extend them | P3 | unit + integration |
| AT-M2-1014 | Policy off or unconfirmed → no proposal can be executed; no erasure without approval | P3 | integration |
| AT-M2-1015 | The accounting period is never applied to contacts, leads or activities | P3 | integration |
| AT-M2-1016 | Next sync does not bring back an erased or restricted customer | P4 | integration |
| AT-M2-1017 | Backup, erase, restore → host refuses to start; reapply; person absent; second run changes nothing | P4 | integration |
| AT-M2-1018 | External journal: no personal data; changed or missing line detected; not writable → erasure refused | P4 | integration |
| AT-M2-1019 | Expired idempotency records, previews and dead letters are purged | P4 | integration |
| AT-M2-1020 | Full erasure request through the screens, keyboard only, fr and ar | P2 | e2e |

## 11. Open decisions

| # | Question | Options | Recommendation | Who |
|---|---|---|---|---|
| **O-19** | How are old audit rows removed or cleaned? ADR-0006 (accepted) asks for a purge job and for anonymisation of the `changes` content, but it also forbids every update and delete, by a trigger that applies to every role. As written, neither can be built. | A. Never edit a row; keep personal values out from the start; delete only whole expired periods, with a separate maintenance role · B. Allow controlled editing of single rows · C. Keep everything for ever | **A.** It fits the tamper detection asked by PP-12, which B would break. It needs an amendment of ADR-0006, written with PP-06 and PP-12. Nothing is blocked before real data | owner, with D-12 for the period |

**For the legal adviser (D-12, gate PP-08):**
1. Every period, its starting point, and the two definitions above (interaction, end of relationship).
2. Is anonymisation enough, or is deletion required? What about the contact's name on an issued quote?
3. Deadlines for each kind of request, and how days are counted.
4. Which refusal reasons are valid, and the wording of answers and of the notice shown on forms.
5. Period for audit events, dead letters, closed requests and server logs.
6. Declarations or authorisations with the CNDP, and transfers abroad (compliance plan C3, C6).
7. What must be kept to respect a marketing objection after an erasure.
8. Custom fields: which sensitive categories to warn about, the wording, and the clearing of all custom values on an erasure.

**References named by the owner:** Law 09-08, CNDP guidance, and Articles 99, 145 and 211 of the General Tax Code. This file does not state what they require. The CNDP publishes the [text of the law](https://www.cndp.ma/wp-content/uploads/2023/11/Loi-09-08-Fr.pdf); our tools could not read it, and no official source for the 3-year and 12-month periods was found.
