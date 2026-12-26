# Tasks

Status: **Validated by the product owner on 2026-12-26 (D-41): O-01 to O-16 as recommended.** O-07, O-08 and O-13 still need confirmation from the accountant and the legal adviser.

## 1. Scope and non-goals
Implements "tasks" of `products/CRM.md`, and "follow-up reminders" of `docs/product/CRM-V1-INPUTS.md` inside the application.

Not included: e-mail, SMS or push reminders (Core has no notification service yet, **O-11**); recurring tasks; calendar sync; checklists. Workflow is another product.

## 2. Domain entities
`crm.tasks`

| Field | Type | Rules |
|---|---|---|
| `title` | varchar(200) | required |
| `description` | varchar(2000) | optional, multi-line |
| `due_date` | date | optional |
| `priority` | enum | `low`, `normal` (default), `high` |
| `status` | enum | `open`, `done`, `cancelled` |
| `assignee_id` | uuid | required, creator by default |
| `completed_at`, `completed_by` | | set exactly when done |
| `account_id`, `contact_id`, `lead_id`, `opportunity_id` | uuid | optional links, see below |
| `custom_fields` | jsonb | [custom fields](21-custom-fields.md); a required one is not checked by the one-step "done" |
| shared | | `version`, archive columns, created/updated |

**Links (same rule for activities, TD-50).** Real foreign keys, not a "type + id" pair, so that the database can guarantee the company:
- A task may have no link.
- A lead link excludes contact and opportunity.
- A contact or opportunity link also fills `account_id` on the server. If both are given, they must belong to the same customer.
- When a lead is converted, its tasks and activities also receive the customer's id.

"Overdue" is computed (open and `due_date` before the business date), never stored.

## 3. Permissions, scope, audit
`crm.tasks.read/create/update/archive`. "Own" means assignee or creator. Assigning to someone else needs `crm.records.manage_all`.
Audit: `crm.task.created/updated/completed/cancelled/reopened/reassigned/archived/restored`. Title and description are masked: they often name people.

## 4. API contract

| Method and path | Permission |
|---|---|
| `GET /crm/tasks?assigneeId=&status=&due=overdue\|today\|week\|none&accountId=&contactId=&leadId=&opportunityId=&archived=&sort=` | read; sort `dueDate` (default, undated last), `priority`, `-createdAt` |
| `GET /crm/tasks/{id}`, `POST /crm/tasks`, `PUT /crm/tasks/{id}` | read, create, update |
| `POST /crm/tasks/{id}/complete`, `/cancel`, `/reopen` | update |
| `POST /crm/tasks/{id}/archive`, `/restore` | archive |
| `GET /crm/tasks/my-summary` | read; `{ overdue, today }` for the current user |

`assigneeId=me` is accepted. Invalid link combinations → 400 on the link field (`crm.tasks.link_invalid`).

## 5. State transitions
`open` → `done` or `cancelled`; both → `open` by reopening. All by the write rule. Editing fields other than the status needs an open task.

## 6. Data ownership
CRM owns the table. No ERP data.

## 7. Migration plan
Migration `CrmTasksActivities` creates tasks and activities together, since they share the link rule. Check constraints for links and completion. Indexes: `(company_id, assignee_id, due_date) WHERE status = 'open'`, and one per link column. Rollback: drop both tables.

## 8. Screens
- **My tasks** (default view): Overdue, Today, This week, Later, No date. Filters for other assignees.
- Navigation badge with the number of overdue and due-today tasks, refreshed on navigation and at most once a minute. The accessible name says the number.
- **Create/edit drawer**, prefilled with the link when opened from a customer, contact, lead or opportunity.
- One-step "done" checkbox with an "Undo" message.
- Tasks section on each linked record.
- At 390 px: cards, with "done" as a large target.

## 9. Edge cases
- Midnight and time zone: "today" is the business date (TD-05), not the browser's.
- Two people complete the same task: the second gets 409 and sees who did it.
- The linked record is archived: the task stays open and shows it.
- The assignee leaves the company: tasks stay, and managers find them with the assignee filter.
- Undo after someone else changed the task → 409, with an explanation.

## 10. Fixtures and acceptance tests
Fixtures: tasks overdue, today, next week and undated, for two users, with each kind of link, dated relative to a fixed test clock.

| ID | Scenario | Level |
|---|---|---|
| AT-M2-501 | Create with each link type; the customer is filled in; invalid combinations → 400 | unit + integration |
| AT-M2-502 | Overdue and today around midnight in Casablanca with a controlled clock | unit |
| AT-M2-503 | Rep assigns to a colleague → 403; manager → 200 and `reassigned` audited | API-authz |
| AT-M2-504 | Summary counts equal the filtered lists | integration |
| AT-M2-505 | Complete, undo, stale version | integration |
| AT-M2-506 | Create from a customer and complete, keyboard only, ar at 390 px | e2e |

## 11. Open decisions
**O-11**: reminders inside the application only.
