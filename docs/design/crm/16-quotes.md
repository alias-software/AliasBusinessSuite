# Quotes

Status: **Validated by the product owner on 2026-12-26 (D-41): O-01 to O-16 as recommended.** O-07, O-08 and O-13 still need confirmation from the accountant and the legal adviser.

> Nothing in this file states a legal or tax rule. Calculation order, rounding, VAT rates, exemption wording, numbering and mandatory mentions are **proposals to be confirmed by the owner's accountant** (O-07, O-08).

## 1. Scope and non-goals
Implements "quotes" and the scenario "quote totals correct". `CRM-V1-INPUTS.md` asks for configurable taxes, discounts, currencies and numbering.

Not included: product catalogue and price lists (lines are typed); invoices, orders and deposits; sending by e-mail; electronic signature; discount approval; exchange rates; creating the quote in the ERP; logo upload.

## 2. Domain entities

**`crm.quotes`**

| Field | Type | Rules |
|---|---|---|
| `number` | varchar(30) | null while draft; assigned at issue; unique per company; never changes |
| `status` | enum | `draft`, `issued`, `accepted`, `rejected`, `cancelled` |
| `account_id` | uuid | required |
| `contact_id`, `opportunity_id` | uuid | optional; same customer |
| `owner_id` | uuid | creator by default |
| `currency` | char(3) | allowed currency (O-10); fixed once a line exists |
| `document_language` | enum | `fr` (default), `en`, `ar` |
| `issue_date` | date | set by the server at issue (business date) |
| `valid_until` | date | required to issue, not before the issue date |
| `customer_address` | varchar(500) | optional; the account has no address yet (D-10) |
| `discount_kind`, `discount_value` | enum, numeric(19,4) | `none`, `percent` (0–100), `amount` (0–subtotal); 2 decimals |
| `notes` | varchar(2000) | printed |
| `subtotal`, `discount_total`, `net_total`, `tax_total`, `grand_total` | numeric(19,4) | server-computed, 2 decimals |
| `customer_snapshot`, `issuer_snapshot` | jsonb | copied at issue |
| `decided_at`, `rejection_reason`, `cancel_reason` | | varchar(500) for reasons |
| `source_quote_id` | uuid | set when created as a copy |
| shared | | `version`, archive columns (drafts only), `search_text` (number, customer name), created/updated |

**`crm.quote_lines`** (1 to 100 to issue)

| Field | Type | Rules |
|---|---|---|
| `position` | integer | order |
| `description` | varchar(500) | required, multi-line |
| `unit` | varchar(20) | optional |
| `quantity` | numeric(19,4) | > 0, ≤ 999,999.9999 |
| `unit_price` | numeric(19,4) | ≥ 0, ≤ 999,999,999.9999, before VAT |
| `discount_percent` | numeric(5,2) | 0–100 |
| `tax_rate_id` | uuid | required |
| `tax_label`, `tax_percent`, `tax_mention` | | copied from the rate; frozen at issue |
| `line_net` | numeric(19,4) | server-computed |

**`crm.quote_tax_totals`**: one row per VAT rate of the quote: percent, base, tax. Kept so that an issued quote never has to be recalculated.

**`crm.tax_rates`**: `name` (varchar 60), `percent` numeric(5,2) 0–100, `mention` (varchar 200, for example an exemption reference), `is_default`, archive columns, `version`. The percentage cannot change once a quote used it: archive it and create a new one.

**`crm.document_settings`**, one row per company: legal name, address, ICE, other identifiers as up to six label/value pairs, footer, default validity in days, number prefix, allowed currencies and default currency, `version`. Label/value pairs avoid deciding here which identifiers are mandatory.

**`crm.number_sequences`**: `(company_id, document_type, period)` unique, `last_value`.

## 3. Permissions, scope, audit
`crm.quotes.read/create/update/issue/cancel/configure`. Recording the customer's answer needs `update`. Changing an answer needs `cancel`.
Audit: `crm.quote.created/updated/issued/accepted/rejected/cancelled/copied/archived/restored`, `crm.tax_rate.*`, `crm.document_settings.updated`. Number, status, dates and totals in clear, plus the number of lines changed; descriptions and notes masked.

## 4. API contract

| Method and path | Permission |
|---|---|
| `GET /crm/quotes?search=&status=&expired=&accountId=&opportunityId=&ownerId=&from=&to=&archived=&sort=` | read; sort `-updatedAt`, `number`, `issueDate`, `grandTotal` |
| `GET /crm/quotes/{id}` | read, with lines and VAT totals |
| `POST /crm/quotes`, `PUT /crm/quotes/{id}` | create, update; the `PUT` replaces all lines |
| `POST /crm/quotes/calculate` | create; computes totals, stores nothing |
| `POST /crm/quotes/{id}/issue`, `/accept`, `/reject`, `/cancel` | issue, update, update, cancel |
| `POST /crm/quotes/{id}/copy` | create + read; new draft |
| `POST /crm/quotes/{id}/archive`, `/restore` | update; drafts only |
| `GET /crm/quotes/{id}/document` | read; the frozen content for printing |
| `GET /crm/tax-rates` | quotes read |
| `POST`, `PUT`, archive on `/crm/tax-rates`; `GET`, `PUT /crm/document-settings` | configure |

- The client sends no total. If it sends one, it is ignored as an unknown member.
- Quantities, prices and percentages are decimal strings. A JSON number is refused.
- `isExpired` is computed in responses.

Errors: 409 `invalid-transition`, `stale-version`, `quote-not-ready` (with the missing elements in `errors`), 400 `crm.quotes.total_too_large`, and line errors as `lines[2].quantity`.

## 5. Calculation, numbering and states

### Totals (proposal, O-07)
All arithmetic uses `decimal` on the server, in one pure class, `QuoteCalculator` (**TD-60**). Rounding is to 2 decimals, half away from zero.

1. Line net = quantity × unit price × (1 − line discount), rounded.
2. Subtotal = sum of line nets.
3. Document discount: percentage of the subtotal, rounded, or the given amount.
4. The discount is shared between VAT rates in proportion to their nets. Each share is rounded down to the cent; missing cents go to the largest remainders (ties: highest rate first). The shares therefore add up exactly.
5. For each rate: base = net − share; VAT = base × rate, rounded **once per rate**, not per line.
6. Net total = subtotal − discount. Grand total = net total + sum of VAT.

**Worked example**

| Line | Quantity × price | Discount | Rate | Net |
|---|---|---|---|---|
| 1 | 3 × 1,250.00 | 10% | 20% | 3,375.00 |
| 2 | 7 × 33.333 | — | 20% | 233.33 (from 233.331) |
| 3 | 2.5 × 480.00 | — | 10% | 1,200.00 |

Subtotal 4,808.33. Document discount 5% = 240.4165 → **240.42**.

| Rate | Net | Discount share | Base | VAT |
|---|---|---|---|---|
| 20% | 3,608.33 | 180.42 | 3,427.91 | 685.58 |
| 10% | 1,200.00 | 60.00 | 1,140.00 | 114.00 |

Net total 4,567.91 + VAT 799.58 = **grand total 5,367.49 MAD**. The rates are examples.

V1 allows only currencies with two decimals, because rounding here and the interface's amount format (D-28) both assume two. MAD, EUR and USD qualify; a three-decimal currency would need a change in both places.

The largest accepted grand total is 999,999,999,999.99, well inside the column and `decimal` precision.

### VAT rates
Rates are data, set per company. **The product ships no rate**, and a quote cannot be issued before at least one exists. A [Moroccan advisory firm's page](https://upsilon-consulting.com/tva-au-maroc/) describes 20% and 10% as the remaining rates for 2026. That is a secondary source, it says nothing about the 2027 finance law, and it does not settle exemptions. The accountant supplies the list with its wording.

### Numbering (proposal, O-08)
Format `DEV-2027-00001`: configurable prefix, year of the issue date, five digits or more, restarting each year, one sequence per company.

No gap and no duplicate under concurrency (**TD-61**):
- The number is taken **at issue**, in the same transaction. Drafts have none, so abandoned drafts leave no gap.
- The transaction first writes the company's sequence row. This locks it, so a second issue waits. It then reads the current value, adds one, and saves it with the quote. No raw SQL is needed.
- If anything fails, the rollback also returns the number.
- The first quote of a year inserts the row. If two do so at once, the unique key refuses one, which then continues with the existing row.
- A unique index on `(company_id, number)` is the last guard. A PostgreSQL sequence was rejected because it leaves gaps on rollback.
- An issued quote is never deleted. A cancelled one keeps its number.

### States

| From | To | Who | Condition |
|---|---|---|---|
| `draft` | `issued` | `issue` + write rule | customer active, 1–100 lines, active VAT rates, validity date, issuer details complete |
| `issued` | `accepted` | `update` + write rule | not expired |
| `issued` | `rejected` | `update` + write rule | reason optional |
| `issued` | `cancelled` | `cancel` | reason required |
| `accepted`, `rejected` | `cancelled` | `cancel` | reason required |

- Only a draft can be edited. At issue, customer, issuer and VAT data are copied; later changes to the customer do not alter the document. A database trigger refuses changes to the lines and amounts of an issued quote (**TD-62**).
- **Expired** is not a stored state: it is `issued` with a validity date before today. An expired quote is copied, not accepted.
- **Revision** = copy to a new draft linked to its source, with current VAT rates. The source is not cancelled automatically.
- After acceptance the screen offers to win the opportunity; nothing happens automatically.

## 6. Data ownership
CRM owns all seven tables. No ERP read or write; how an accepted quote reaches Sage is outside V1 and needs its own ADR (ADR-0007 has no write interface).

### PDF and printing (O-15)

| Option | For | Against |
|---|---|---|
| **A. Print page, saved as PDF by the browser** (recommended) | no dependency or licence; the browser handles Arabic text correctly; works on-premises | the user prints it; page numbers depend on the browser; no file kept on the server |
| B. .NET PDF library | file produced by the server | QuestPDF's licence depends on revenue (`docs/DEPENDENCIES.md`, avoid list); others need a check of licence and Arabic shaping |
| C. Headless browser on the server | same look as A, produced by the server | heavy extra component to install, patch and secure |

With A, the frozen content in the database is the reference, so the same quote always prints the same data.

## 7. Migration plan
Migration `CrmQuotes`, after opportunities: seven tables, composite keys (including lines to quotes), check constraints (state against number, date and snapshot; amounts; percentages), unique keys above, one default VAT rate at most, and the immutability trigger. Indexes: `(company_id, status, valid_until)`, `(company_id, account_id)`, `(company_id, opportunity_id)`, `(company_id, owner_id)`, search. No VAT data in the migration. Rollback: drop the tables; issued quotes would be lost, so after first real use the rollback is a restore (PP-04).

## 8. Screens
- **Quotes list** with status, expiry and total; "Awaiting an answer" preset.
- **Quote editor**, full page: header, lines, discounts, totals. Totals come from `/calculate` after a short pause; the last ones are greyed meanwhile. Lines can be added, moved with buttons and removed by keyboard. At 390 px each line is a card and the grand total stays visible.
- **Quote page** with status, actions, copy history and "Print / save as PDF".
- **Print page**, A4, in the document language, with VAT details, page breaks that do not cut a line, and "DRAFT" on drafts. Amount format as D-28.
- **Settings › Quotes**: issuer details, numbering with a preview, VAT rates, currencies. A checklist shows what is missing before the first issue.
- The document language is independent of the user's interface language.

## 9. Edge cases
- Two users issue two quotes at once → consecutive numbers. The same quote issued twice → one number, the other 409.
- A VAT rate is archived while a draft uses it → issue refused, line highlighted.
- 100% discount → total zero, allowed.
- An amount discount larger than the subtotal after a line was removed → 400.
- An issue at 23:59:59 on 31 December → year of the business date.
- A customer changes name after issue → the document keeps the old name.
- The prefix changes mid-year → the sequence continues; the new prefix applies to later quotes.
- Mixed Arabic and French descriptions, long words, 100 lines → no overflow in print.

## 10. Fixtures and acceptance tests
Fixtures: fictional VAT rates labelled "Démo", a fictional issuer with ICE `000000000000001`, the worked example, and a table of calculation cases agreed with the accountant.

| ID | Scenario | Level |
|---|---|---|
| AT-M2-601 | Worked example, plus the accountant's cases, to the cent | unit |
| AT-M2-602 | Generated cases: VAT shares sum to the discount; bases sum to the net total; no negative base | unit |
| AT-M2-603 | Client totals ignored; JSON numbers refused; stored totals equal recalculated ones | integration |
| AT-M2-604 | 50 parallel issues, some forced to fail → numbers consecutive, no gap, no duplicate | integration |
| AT-M2-605 | First issue of a year in parallel; two companies have independent sequences | integration |
| AT-M2-606 | State table × roles; expired quote cannot be accepted | API-authz |
| AT-M2-607 | After issue: customer, issuer and rate changes do not alter the document; raw update of a line refused by the database | integration |
| AT-M2-608 | Contact, opportunity or VAT rate of another company → 400 | integration |
| AT-M2-609 | Copy → new draft, no number, current rates, linked to the source | integration |
| AT-M2-610 | Body of 100 Arabic lines accepted; above 256 KB refused | integration |
| AT-M2-611 | Create, issue, print preview, accept; fr and ar; document in each language | e2e |

## 11. Open decisions
- **O-07** (owner + accountant): VAT rates, exemption wording, rounding method, mandatory mentions.
- **O-08** (owner + accountant): number format and yearly restart.
- **O-10**: currencies. **O-15**: PDF method.
