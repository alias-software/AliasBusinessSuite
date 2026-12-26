# Global search

Status: **Validated by the product owner on 2026-12-26 (D-41): O-01 to O-16 as recommended.** O-07, O-08 and O-13 still need confirmation from the accountant and the legal adviser.

## 1. Scope and non-goals
Implements "search" of `products/CRM.md`: one box in the header that finds a customer, person, lead, opportunity or quote. List filters are in the feature files.

Not included: tasks and activity text; [custom fields](21-custom-fields.md); typo tolerance; saved searches; a separate search engine.

## 2. Domain entities
No new table. Uses `search_text` (TD-07):

| Object | Searched fields |
|---|---|
| Customer | name, code, ICE, city |
| Contact | names, e-mail, phone digits |
| Lead | company name, names, e-mail, phone digits |
| Opportunity | title |
| Quote | number, customer name |

Phone numbers match without spaces or punctuation. A term with several words must match all of them, in any order.

## 3. Permissions, scope, audit
`crm.search.use`, plus the read permission of each object. An object type that the user may not read is **neither searched nor mentioned**. Results use `CrmVisibility`. Archived records are excluded.
Searches are not audited. The term may contain a person's name, so it never reaches application logs; the deployment guide must also tell operators not to log query strings at the reverse proxy.

## 4. API contract
`GET /api/v1/crm/search?q=&types=&limit=`
- `q`: 2 to 100 characters after trimming, same character rules as list search.
- `types`: optional list of `account`, `contact`, `lead`, `opportunity`, `quote`. An unknown type → 400. A known but unreadable type is treated as absent.
- `limit`: per type, 1 to 10, default 5.

Answer: `{ groups: [{ type, items: [{ id, title, subtitle, status? }], hasMore }] }`.
**No total count**: `hasMore` is enough, and exact counts would be slow and could reveal hidden records. The linked customer in `subtitle` follows the linked-name rule of shared §3.

Order: exact code or number first, then starts-with, then contains; then by title.

Rate limit: 60 requests per minute and user (configurable), 429 with `Retry-After`.

## 5. State transitions
N/A — read only.

## 6. Data ownership
CRM tables only. `search_text` is derived data owned by each feature and rebuilt whenever its source fields change. Anonymisation rebuilds it as well.

## 7. Migration plan
No own migration: each feature creates its column and index. A maintenance command `db rebuild-search` recomputes the column if the normalisation rule changes.

## 8. Screens
- Header search box, `Ctrl+K` and `/` (not while typing in a field). At 390 px an icon opens a full-screen search.
- Results grouped by type while typing (300 ms pause). Arrow keys, Enter to open, Escape to close; combobox pattern with announced result counts per group as shown.
- "See all in Customers" opens the list with the same term.
- States: too short, loading, nothing found, error with retry, offline.
- In Arabic the box and results mirror; codes stay left-to-right.

## 9. Edge cases
- A two-letter term cannot use a trigram index. If measurement is too slow at baseline volume, the minimum becomes 3 characters.
- Fast typing: older answers are cancelled and never replace newer ones.
- `%`, `_`, quotes: literal.
- A result archived or deleted before the click: "not found" page.
- An ICE pasted with spaces: digits-only terms ignore inner spaces.

## 10. Fixtures and acceptance tests

| ID | Scenario | Level |
|---|---|---|
| AT-M2-801 | Each object type found by each of its fields; accents, case, Arabic diacritics, phone formats | integration |
| AT-M2-802 | Identical names in companies A and B → only the active company's | integration |
| AT-M2-803 | Role without contact permission: no contact group, same answer whether or not a contact matches | API-authz |
| AT-M2-804 | Archived, anonymised and restricted records never returned | integration |
| AT-M2-805 | Term absent from application logs | integration |
| AT-M2-806 | p95 under 500 ms on the baseline volume | performance |
| AT-M2-807 | Keyboard-only and screen-reader names; fr and ar; three widths | e2e |

## 11. Open decisions
None for the owner. TD-08 (`pg_trgm`) is confirmed by the `database` and `performance` agents.
