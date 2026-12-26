# Activities

Status: **Validated by the product owner on 2026-12-26 (D-41): O-01 to O-16 as recommended.** O-07, O-08 and O-13 still need confirmation from the accountant and the legal adviser.

## 1. Scope and non-goals
Implements "activities" of `products/CRM.md`: the record of what happened with a customer.

A task is something to do; an activity is something done. Not included: sending or importing e-mails, call recording, attachments (GED is another product), automatic logging.

## 2. Domain entities
`crm.activities`

| Field | Type | Rules |
|---|---|---|
| `type` | enum | `call`, `meeting`, `visit`, `email`, `note` |
| `occurred_at` | timestamptz | required, default now, at most 24 hours in the future |
| `subject` | varchar(200) | required |
| `body` | varchar(4000) | optional, multi-line, plain text |
| `author_id` | uuid | the creating user, never editable |
| links | | as [tasks](14-tasks.md) §2, but **at least one is required** |
| `custom_fields` | jsonb | [custom fields](21-custom-fields.md); quick add shows only the required ones |
| shared | | `version`, archive columns, created/updated |

`email` means "I exchanged an e-mail"; the CRM sends nothing.

## 3. Permissions, scope, audit
`crm.activities.read/create/update/archive`. "Own" means author. Anyone with the create permission may log an activity on any record they can read, including a colleague's customer.
Audit: `crm.activity.created/updated/archived/restored`; type, date and links in clear, subject and body masked.

## 4. API contract

| Method and path | Permission |
|---|---|
| `GET /crm/activities?accountId=&contactId=&leadId=&opportunityId=&type=&authorId=&from=&to=&archived=` | read; newest first |
| `GET /crm/activities/{id}`, `POST /crm/activities`, `PUT /crm/activities/{id}` | read, create, update |
| `POST /crm/activities/{id}/archive`, `/restore` | archive |

The customer filter returns everything recorded for the customer, including through its contacts, opportunities and converted leads. No text search in V1: the body is not in global search, so personal remarks do not surface in unrelated results.

`totalCount` over a million rows can be slow. The list answers `hasMore` instead when no link filter is given (**TD-55**).

## 5. State transitions
Active ↔ archived only. An edited activity shows "modified" with the date.

## 6. Data ownership and personal data
CRM owns the table. This is the most sensitive free text in the CRM: users can type anything about a person.
- The form shows a short reminder to record business facts only.
- The text never enters the audit trail, logs, search or error messages.
- Export excludes activities in V1.
- On an erasure request, the approver reviews each linked activity and clears or keeps its text ([privacy](20-privacy-and-retention.md) §5). Nothing is deleted automatically.
- Calls, meetings, visits and e-mails count as a "meaningful interaction" for retention; notes do not (provisional).

## 7. Migration plan
Part of `CrmTasksActivities`. Indexes: `(company_id, account_id, occurred_at DESC)`, the same for contact, lead and opportunity, and `(company_id, occurred_at DESC)`.

## 8. Screens
- **Timeline** on the customer, contact, lead and opportunity pages: grouped by day, icon and text for each type, "show more".
- **Quick add** at the top of the timeline: type, subject, text. "And create a follow-up task" opens the task form prefilled after saving.
- **Edit drawer** for the author.
- No separate navigation entry in V1; activities are always read in context. Recent ones appear on the dashboard only if the owner asks for it (O-09).
- At 390 px, quick add opens as a full-height drawer.

## 9. Edge cases
- Mixed French and Arabic text: each paragraph gets its own direction.
- Line breaks are kept; HTML is shown as text.
- A contact changes customer: old activities stay with the old customer.
- An anonymised contact: activities remain, and the name shown is the marker.
- A draft is lost when offline: the form stays open, with the text, until the connection returns.

## 10. Fixtures and acceptance tests
Fixtures: thirty invented activities over all types and links, some in Arabic, one with HTML-like text, one with 4,000 characters.

| ID | Scenario | Level |
|---|---|---|
| AT-M2-521 | Create with each link; no link → 400; future date → 400 | integration |
| AT-M2-522 | Customer timeline contains contact, opportunity and converted-lead activities once each, in order | integration |
| AT-M2-523 | A rep logs on a colleague's customer → 201; edits a colleague's activity → 403 | API-authz |
| AT-M2-524 | Subject and body appear in no audit row, log line or problem response | integration |
| AT-M2-525 | HTML-like text is displayed literally | e2e |
| AT-M2-526 | Timeline first page p95 under 500 ms with one million rows | performance |

## 11. Open decisions
**O-13**: provisional answers given by D-42; legal questions in [privacy](20-privacy-and-retention.md) §11.
