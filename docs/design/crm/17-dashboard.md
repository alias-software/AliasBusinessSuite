# Dashboard

Status: **Validated by the product owner on 2026-12-26 (D-41): O-01 to O-16 as recommended.** O-07, O-08 and O-13 still need confirmation from the accountant and the legal adviser.

## 1. Scope and non-goals
Implements "dashboard" of `products/CRM.md` ("sales dashboards and KPIs" in `CRM-V1-INPUTS.md`): one fixed page that answers "what should I do today, and how are sales going?".

Not included: configurable dashboards, targets, forecasts, comparisons with past periods, scheduled reports. Those belong to BI.

## 2. Domain entities
No new table. Figures are computed on request.

| Card (proposal, **O-09**) | Definition |
|---|---|
| My tasks | open tasks assigned to me: overdue, due today |
| New leads | leads created in the last 30 days, not yet converted or disqualified |
| Open opportunities | count and amount by stage and currency |
| Won and lost this month | count and amount by currency, `closed_at` in the current business month |
| Quotes awaiting an answer | issued, not expired: count and total by currency |
| Quotes expiring soon | issued, `valid_until` within 7 days: the five nearest |

Opportunities without an amount are counted, and the card says how many have none. Amounts in different currencies are never added.

## 3. Permissions, scope, audit
`crm.dashboard.read` opens the page. Each card also needs the read permission of its data. A missing permission **removes the card from the response**; it does not return zero, which would be a false statement.

Every figure uses `CrmVisibility` (shared §3), so a count can never include a record that the user could not open. Archived records are excluded.

`scope=mine|all`: `mine` filters on owner or assignee and is the default for a SalesRep. Under O-01 `all` reveals nothing new. If private records are chosen instead, `all` returns only what the user may see.

No audit events.

## 4. API contract
`GET /api/v1/crm/dashboard?scope=mine|all` → `{ asOf, businessDate, scope, cards: { tasks?, leads?, opportunities?, closedThisMonth?, quotesPending?, quotesExpiring? } }`.
Absent card = not permitted. Money as in shared §8. 400 on another scope value. Response `no-store`.

## 5. State transitions
N/A — read only.

## 6. Data ownership
Reads CRM tables only. No ERP figure (turnover, balance) in V1.

## 7. Migration plan
No table. Uses the indexes of the feature migrations. If measurement shows a need, one index-only migration: `(company_id, closed_at)` on opportunities.

## 8. Screens
- Home page of the CRM. Greeting-free, with the date and the scope switch.
- Cards with a number, a label and a link to the matching filtered list. The list shows the same number.
- The stage breakdown is a table with proportional bars drawn in CSS: no chart library, and readable without colour.
- Each card loads with a skeleton. A failure of the request shows one error with retry.
- Empty: "No open opportunity", with a create action if permitted.
- 1440: three columns; 768: two; 390: one, tasks first. Bars run from right to left in Arabic.

## 9. Edge cases
- Month boundary and Ramadan clock change: computed with the business time zone from time-zone data.
- Two figures read at different instants could disagree: all queries of one request run in one read-only repeatable-read transaction (**TD-70**).
- Pipeline not configured: the card shows a link to settings, or an explanation for others.
- Company switch: old figures disappear before new ones load.

## 10. Fixtures and acceptance tests
Fixtures: the shared demo set with figures known in advance, computed for a fixed clock.

| ID | Scenario | Level |
|---|---|---|
| AT-M2-701 | Every figure equals the expected value and the `totalCount` of its linked list | integration |
| AT-M2-702 | Company B data never changes company A figures | integration |
| AT-M2-703 | Role without quote permission: no quote card; no number that reveals quotes | API-authz |
| AT-M2-704 | `mine` for two reps; archived records excluded | integration |
| AT-M2-705 | MAD and EUR shown separately, never summed | integration |
| AT-M2-706 | Month boundary in Casablanca with a controlled clock | unit |
| AT-M2-707 | Full page under 3 s on the baseline volume with 50 active users | performance |
| AT-M2-708 | Three languages, three widths, axe | e2e |

## 11. Open decisions
**O-09**: which figures. **O-01** affects what `all` contains.
