# Quotes

Status: **Validated by the product owner on 2026-12-26 (D-41), then extended the same day with the owner's Moroccan accounting requirements (D-42).** O-17 and O-18 (section 11) decided as recommended: option A for both (D-44).

> The VAT codes, rounding, numbering and document content below are the owner's **provisional defaults**, approved for development and synthetic data only. They are not a legal or accounting certification. The accountant's validation (D-12, gate PP-18) is mandatory before a real customer uses them.

In this file, a "validated quotation" in the owner's requirements is a quote that has been **issued**.

## 1. Scope and non-goals
Implements "quotes" and the scenario "quote totals correct" of `products/CRM.md`, and sections 1 to 4 of D-42.

Not included: product catalogue and price lists (lines are typed); invoices, orders and deposits; sending by e-mail; electronic signature; discount approval; exchange rates; creating the quote in the ERP; tax rules that pick a VAT code from the customer or product.

**Quote and invoice stay separate.** This module knows one document type, `quote`. The printed title comes from fixed translations ("Devis", "Quotation", "عرض أسعار") and cannot be changed to "Facture" by a setting. A future invoice gets its own tables, number series and design.

## 2. Domain entities
All tables are company-owned (shared §1).

### Tax master
**`crm.tax_codes`**

| Field | Type | Rules |
|---|---|---|
| `code` | varchar(10) | unique per company, ignoring case; fixed once used |
| `name_fr`, `name_en`, `name_ar` | varchar(60) | French required; the others fall back to French |
| `classification` | enum | `taxable`, `exempt`, `out_of_scope`; fixed once used |
| `reason_policy` | enum | `none`, `optional`, `required`: must a line carry an exemption reason? |
| `is_default` | boolean | at most one per company |
| `is_provisional`, `confirmed_at`, `confirmed_by`, `confirmation_reference` | | see "Provisional values" in section 5 |
| shared | | archive columns, `version` |

**`crm.tax_rates`**, the history of each code: `tax_code_id`, `percent` numeric(5,2) from 0 to 100, `valid_from` date. A rate applies from its start date until the next one starts (**TD-63**). The unique key `(company_id, tax_code_id, valid_from)` therefore makes both overlaps and holes impossible. A code that is not `taxable` accepts only 0. A rate used by an issued quote can be neither changed nor removed; a new rate is a new row.

**`crm.exemption_reasons`**: `code`, `text_fr` (required), `text_en`, `text_ar` (varchar 200), `classification` (`exempt` or `out_of_scope`), archive columns, `version`. The product ships no wording, because the wording is a legal text.

"Tax classifications" in D-42 is read as the classification of a VAT code. Classifying customers and products only makes sense with a catalogue.

### Quote
**`crm.quotes`**

| Field | Type | Rules |
|---|---|---|
| `number`, `revision` | varchar(30), integer | null while draft; set at issue; unique together per company; never change |
| `number_period`, `number_value` | varchar(7), bigint | the counter behind the number; used for sorting |
| `status` | enum | `draft`, `issued`, `accepted`, `rejected`, `superseded`, `cancelled` |
| `account_id` | uuid | required |
| `contact_id`, `opportunity_id` | uuid | optional; same customer |
| `owner_id` | uuid | creator by default |
| `currency` | char(3) | allowed currency (O-10); fixed once a line exists |
| `document_language` | enum | `fr` (default), `en`, `ar` |
| `issue_date` | date | set by the server at issue (business date) |
| `valid_until` | date | required to issue, not before the issue date |
| `billing_address` | varchar(500) | required to issue by default (company setting); prefilled from the customer's last issued quote, because the account has no address yet (D-10) |
| `commercial_reference` | varchar(60) | optional free text |
| `discount_kind`, `discount_value` | enum, numeric(19,4) | `none`, `percent` (0–100), `amount` (0–subtotal); 2 decimals |
| `payment_terms`, `delivery_terms` | varchar(500) | prefilled from the company defaults |
| `commercial_conditions` | varchar(4000) | prefilled from the template, editable |
| `notes` | varchar(2000) | printed |
| `template_id` | uuid | the company's default template unless chosen |
| `subtotal`, `discount_total`, `net_total`, `tax_total`, `grand_total` | numeric(19,4) | server-computed, at currency precision |
| `customer_snapshot`, `issuer_snapshot`, `calculation_snapshot`, `template_snapshot` | jsonb | copied at issue (section 5) |
| `contact_snapshot` | jsonb | the contact's name, kept apart from the rest so that it can be erased alone ([privacy](20-privacy-and-retention.md) §5) |
| `custom_fields` | jsonb | draft values of the [custom fields](21-custom-fields.md); empty after issue |
| `custom_snapshot`, `custom_personal_snapshot` | jsonb | definitions and values frozen at issue; personal and text ones apart, so that they can be erased alone |
| `decided_at`, `rejection_reason`, `cancel_reason` | | varchar(500) for reasons |
| `source_quote_id` | uuid | set when created as a copy |
| `root_quote_id`, `previous_quote_id` | uuid | revision chain |
| shared | | `version`, archive columns (drafts only), `search_text` (number, customer name, commercial reference), created/updated |

**`crm.quote_lines`** (1 to 100 to issue)

| Field | Type | Rules |
|---|---|---|
| `position` | integer | order |
| `description` | varchar(500) | required, multi-line |
| `unit` | varchar(20) | optional |
| `quantity` | numeric(19,4) | > 0, below 1,000,000; **3 decimals** by default |
| `unit_price` | numeric(19,4) | ≥ 0, below 1,000,000,000, before VAT; **4 decimals** by default |
| `discount_percent` | numeric(5,2) | 0–100, 2 decimals |
| `tax_code_id` | uuid | required |
| `exemption_reason_id` | uuid | according to the code's `reason_policy` |
| `tax_rate_id`, `tax_code`, `tax_classification`, `tax_percent`, `tax_reason` | | copied; frozen at issue |
| `line_net` | numeric(19,4) | server-computed |

**`crm.quote_tax_totals`**: one row per VAT **code** of the quote, with code, classification, percent, net, discount share, base and tax. An issued quote never has to be recalculated.

### Settings
**`crm.document_settings`**, one row per company:
- Issuer: legal name, address, `ice`, `tax_id` (IF), `trade_register` (RC), `business_tax_id` (Patente), and up to four further label/value pairs.
- Defaults: validity in days, payment terms, delivery terms, allowed currencies and default currency.
- Calculation policy: `quantity_decimals` (0–4, default 3), `unit_price_decimals` (0–4, default 4), `rounding_method`, `rounding_mode` (section 5).
- `billing_address_required` (default yes), the provisional and confirmation fields, `version`.

Which issuer fields block an issue is a list in this row, not code. Provisional default: legal name, address, ICE, IF, RC, Patente.

**`crm.quote_templates`**: `name`, `is_default`, and the options listed under "Templates" in section 6; archive columns, `version`.

**`crm.document_files`**: the logo. `kind`, `content` bytea, `size`, `width`, `height`, `sha256`, `created_by`. Rows are never changed; a new logo is a new row.

**`crm.number_formats`** and **`crm.number_counters`**: section 5, "Numbering engine".

## 3. Permissions, scope, audit
`crm.quotes.read/create/update/issue/cancel/configure`. Recording the customer's answer needs `update`. Changing an answer needs `cancel`. Revising needs `create` and the write rule on the quote. Tax master, settings, templates, logo and numbering need `configure`.

Audit: `crm.quote.created/updated/issued/accepted/rejected/superseded/cancelled/copied/revised/archived/restored`, `crm.tax_code.*`, `crm.tax_rate.*`, `crm.exemption_reason.*`, `crm.document_settings.updated`, `crm.quote_template.*`, `crm.document_file.uploaded`, `crm.number_format.changed`, and `crm.settings.confirmed` with the reference typed by the administrator.
Number, status, dates, VAT codes and totals are in clear, plus the number of lines changed. Descriptions, addresses, conditions and notes are masked. For a file: size and hash only.

## 4. API contract

| Method and path | Permission |
|---|---|
| `GET /crm/quotes?search=&status=&expired=&accountId=&opportunityId=&ownerId=&from=&to=&archived=&sort=` | read; sort `-updatedAt`, `number`, `issueDate`, `grandTotal` |
| `GET /crm/quotes/{id}` | read, with lines and VAT totals |
| `GET /crm/quotes/{id}/revisions` | read; the version history |
| `POST /crm/quotes`, `PUT /crm/quotes/{id}` | create, update; the `PUT` replaces all lines |
| `POST /crm/quotes/calculate` | create; computes totals, stores nothing |
| `POST /crm/quotes/{id}/issue`, `/accept`, `/reject`, `/cancel` | issue, update, update, cancel |
| `POST /crm/quotes/{id}/revise` | create; new draft in the same chain |
| `POST /crm/quotes/{id}/copy` | create + read; new, unrelated draft |
| `POST /crm/quotes/{id}/archive`, `/restore` | update; drafts only |
| `GET /crm/quotes/{id}/document` | read; the frozen content for printing |
| `GET /crm/tax-codes?at=` | quotes read; codes with the rate valid on that date |
| `POST`, `PUT`, archive on `/crm/tax-codes`, `/crm/exemption-reasons`, `/crm/quote-templates` | configure |
| `POST`, `PUT`, `/remove` on `/crm/tax-codes/{id}/rates` | configure; unused rates only for the last two |
| `GET`, `PUT /crm/document-settings`; `GET`, `PUT /crm/number-formats/quote` | configure |
| `POST /crm/document-settings/confirm` | configure; section 5, "Provisional values" |
| `POST /crm/document-files` (body `image/png`), `GET /crm/document-files/{id}` | configure; quotes read |

- The client sends no total. If it sends one, it is ignored as an unknown member.
- Quantities, prices and percentages are decimal strings. A JSON number is refused, and so is a value with more decimals than the setting allows. The server never rounds what the user typed.
- `isExpired` is computed in responses.

Errors: 409 `invalid-transition`, `stale-version`, `quote-not-ready` (with the missing elements in `errors`), `quote-totals-changed`, `numbering-conflict`, `revision-in-progress`, `rate-in-use`; 400 `crm.quotes.total_too_large`, `crm.files.invalid_png`; 413 `file-too-large`; line errors as `lines[2].quantity`.

## 5. Calculation, numbering and states

### Provisional values and how a company gets them (TD-69)
Nothing is a constant in the code, and **no migration writes a VAT code, rate or number format into a database**.

1. The starting values are a data file shipped with the product, `starter/ma-provisional.json`: the four codes below, the calculation policy and the number format.
2. A company receives them only when an operator asks for it: `db setup-company … --starter ma-provisional --effective-from <date>`. The start date has no default, because the owner gave none. Without the option, the company starts empty and the administrator types the values.
3. Every loaded row is marked **provisional**, and the settings screen says "Provisoire, à confirmer".
4. After the accountant's answer, the administrator corrects the values and confirms them, with a reference such as the date of the letter.
5. A deployment has a mode, `Alias:DataMode`: `live` (default) or `synthetic`. In `live`, a quote cannot be issued while a value it uses is unconfirmed (409 `quote-not-ready`). In `synthetic`, it can, and the document carries "DÉMONSTRATION". A forgotten setting therefore blocks instead of letting unchecked values through.

This is a technical guard. It does not replace gate PP-18, which needs the professional's validation.

| Code | Percent | Classification | Exemption reason |
|---|---|---|---|
| `TVA20` | 20 | taxable | none |
| `TVA10` | 10 | taxable | none |
| `EXO` | 0 | exempt | required |
| `HORS` | 0 | out of scope | optional |

Earlier rates are not included: the accountant supplies them if they are needed.

**EXO and HORS both give no VAT but are never merged.** They have their own rows in the VAT totals, in the API and on the document ("Exonéré" and "Hors champ de TVA"). For both, the VAT column shows a dash instead of "0%". Both amounts are part of the total HT; whether an out-of-scope amount belongs there is a question for the accountant.

### Which rate applies
The rate valid on the **issue date**. A draft shows today's rate. If the recalculation at issue gives other totals than those saved, for example because a new rate started overnight, the answer is 409 `quote-totals-changed`: the user sees the new totals, saves and issues again. Nobody issues an amount they have not seen.

### Totals (TD-60, TD-64)
All arithmetic uses C# `decimal` on the server, in one pure class, `QuoteCalculator`. It receives the lines, the policy and the currency's number of decimals. Default method:

1. Line net = quantity × unit price × (1 − line discount), rounded to the currency.
2. Subtotal = sum of line nets.
3. Document discount: percentage of the subtotal, rounded, or the given amount.
4. The discount is shared between VAT **codes** in proportion to their nets. Each share is rounded down to the cent; missing cents go to the largest remainders (ties: highest rate, then code). The shares add up exactly.
5. For each code: base = net − share; VAT = base × rate, rounded **once per code**.
6. Total HT = subtotal − discount. Total TTC = total HT + sum of VAT.

**Worked example** (default method, half away from zero)

| Line | Quantity × price | Discount | Code | Net |
|---|---|---|---|---|
| 1 | 3 × 1,250.0000 | 10% | TVA20 | 3,375.00 |
| 2 | 7 × 33.3330 | — | TVA20 | 233.33 (from 233.331) |
| 3 | 2.500 × 480.0000 | — | TVA10 | 1,200.00 |
| 4 | 1.125 × 213.3333 | — | TVA10 | 240.00 (from 239.9999625) |
| 5 | 1 × 500.0000 | — | EXO | 500.00 |
| 6 | 2 × 75.5000 | — | HORS | 151.00 |

Subtotal 5,699.33. Document discount 5% = 284.9665 → **284.97**.

| Code | Net | Discount share | Base | VAT |
|---|---|---|---|---|
| TVA20 | 3,608.33 | 180.42 (180.41 + the missing cent) | 3,427.91 | 685.58 (from 685.582) |
| TVA10 | 1,440.00 | 72.00 | 1,368.00 | 136.80 |
| EXO | 500.00 | 25.00 | 475.00 | — |
| HORS | 151.00 | 7.55 | 143.45 | — |
| **Total** | 5,699.33 | 284.97 | 5,414.36 | 822.38 |

Total HT 5,414.36 + VAT 822.38 = **total TTC 6,236.74 MAD**.

### Rounding methods
Two settings per company, frozen on each issued quote:

| Setting | Values |
|---|---|
| `rounding_method` | `group` (default, as above) · `line`: VAT is rounded on every line, then added; the document discount is shared between lines · `total`: line nets stay unrounded; only the base and VAT of each code are rounded |
| `rounding_mode` | `half_away_from_zero` (default) · `half_to_even` · `toward_zero` |

The methods really differ. Three lines of 0.5 × 0.33 at 20%:

| Method | Total HT | VAT | Total TTC |
|---|---|---|---|
| `group` | 0.51 | 0.10 | 0.61 |
| `line` | 0.51 | 0.09 | 0.60 |
| `total` | 0.50 | 0.10 | 0.60 |

With `total`, the printed line amounts may not add up to the total HT; the document then says so.

**Matching Sage X3 and Sage 100.** We do not know how either product rounds, and nothing here claims to. For each ERP and version:
1. A person types an agreed set of quotes into the ERP's **sandbox**, including half-cent cases, discounts and several VAT codes.
2. The ERP's results are recorded as test data, with the version and its rounding settings.
3. A test runs the calculator with all nine combinations. The combination that matches every case is documented for that ERP.
4. If none matches, the difference goes back to design. Nobody adjusts an amount to hide it.

This depends on sandbox access (D-05) and never writes to an ERP from ALIAS. Until then, no document or screen says "compatible with Sage rounding".

### Limits
Amounts use the currency's number of decimals. V1 allows only currencies with two, because the interface's amount format (D-28) assumes two: MAD, EUR and USD. The largest accepted total TTC is 999,999,999,999.99, well inside the column and `decimal` precision.

### Snapshots
At issue, the quote copies:
- customer (name, ICE, billing address) and, separately, the contact's name;
- issuer details;
- calculation: method, mode, decimals, calculator version, and for each code its classification, percent and exemption text;
- template options, texts and the logo's id;
- custom fields: names in three languages, type, value, order and print mark (TD-115).

Recalculating an issued quote from its snapshot must give the stored totals; a test checks this for every calculator version kept in the code. A database trigger refuses changes to the lines, amounts and snapshots of an issued quote (**TD-62**). The only exception is replacing `contact_snapshot` or `custom_personal_snapshot` by the erasure marker.

### Numbering engine (TD-61, TD-65)
**Format**, one current row per company and document type, with history:

| Component | Values | Default |
|---|---|---|
| `prefix` | 1 to 10 letters or digits | `DEV` |
| `date_part` | none, year, year and month | year |
| `separator` | `-` or `/` | `-` |
| `min_digits` | 3 to 10 | 5 |
| `reset` | never, yearly, monthly | yearly |
| `effective_from` | date | — |

Result: `DEV-2027-00001`. Sage X3 counters are the inspiration only: no X3 setting is read or copied.

**Counter:** `(company_id, document_type, period)` unique, `last_value`. The period follows the reset: `2027`, `2027-03` or `all`.

- **At issue only**, in the same transaction. Drafts have no number, so abandoned drafts leave no gap.
- **Concurrency.** The transaction first writes the counter row, which locks it; a second issue waits. It then reads the value, adds one and saves it with the quote. No raw SQL. A failure rolls back the number too. A PostgreSQL sequence was rejected because it leaves gaps on rollback.
- **First quote of a period.** If two transactions insert the counter at once, the unique key refuses one, which is retried once from the start.
- **Uniqueness.** The unique index on `(company_id, number, revision)` is the last guard. If it ever refuses, the answer is 409 `numbering-conflict` and nothing is written.
- **Never reused.** An issued quote is never deleted, a cancelled one keeps its number, and no screen can lower a counter.
- **Reset needs its date part.** Yearly needs the year and monthly needs the month in the number; otherwise the settings are refused, because numbers would repeat.
- **Changes during a period.** Prefix, separator and digits may change at any time, for later quotes; the counter continues. Date part and reset may change at once only if nothing was issued in the current year; otherwise from the next 1 January. This keeps numbers unique without renumbering.
- **Length overflow.** `min_digits` is a minimum. After 99,999 comes 100,000, never a restart or a cut. Sorting uses the counter value, so it stays correct. The settings screen warns at 90% of the planned length.
- **Late issue.** The year is that of the issue date in the business time zone.

"No gaps" means that the engine creates none. Restoring an old backup can lose numbers already sent to customers; the restore runbook (PP-04) must raise the counters above the highest number known.

### States

| From | To | Who | Condition |
|---|---|---|---|
| `draft` | `issued` | `issue` + write rule | customer active, 1–100 lines, usable VAT codes with a rate on the date, required reasons, validity date, billing address, issuer details, required custom fields, values confirmed in `live` mode |
| `issued` | `accepted` | `update` + write rule | not expired |
| `issued` | `rejected` | `update` + write rule | reason optional |
| `issued` | `superseded` | system | when its revision is issued |
| `issued`, `accepted`, `rejected` | `cancelled` | `cancel` | reason required |

- Only a draft can be edited. **Expired** is not a stored state: it is `issued` with a validity date before today. It cannot be accepted; it can be revised or copied.
- After acceptance the screen offers to win the opportunity; nothing happens automatically.

### Revisions and version history (TD-66)
- `revise` is allowed on an `issued` (also expired) or `rejected` quote. It creates a draft with the same content and current VAT rates. The original stays valid and unchanged until the revision is issued.
- One draft revision per chain; a second attempt answers 409 `revision-in-progress` with the id of the open draft.
- At issue, the revision takes the **same number** and the next revision index: `DEV-2027-00001`, then `DEV-2027-00001 rév. 1` (**O-17**). In the same transaction the previous quote becomes `superseded` if it was `issued`; a rejected one stays rejected.
- Both transactions write the previous quote's row, so accepting the old version while the new one is issued gives one success and one 409.
- An `accepted` quote cannot be revised: cancel it with a reason, or copy it.
- The history lists every version with date, author, total and status, and each one can still be opened and printed. A superseded document prints "REMPLACÉ PAR LA RÉVISION 1".
- **Copy** is different: a new, unrelated quote that gets its own number.
- Both carry over the custom fields that are still active. The others are listed for the user and stay on the original.

## 6. Data ownership and document
CRM owns all tables of this module. No ERP read or write; how an accepted quote reaches Sage is outside V1 and needs its own ADR (ADR-0007 has no write interface).

### Document content

| Content (D-42) | Source |
|---|---|
| Logo, legal name, address | template, issuer snapshot |
| ICE, IF, RC, Patente | issuer snapshot |
| Customer name, billing address, ICE | customer snapshot; without an ICE the line is left out, and the editor warns before issue |
| Number with revision, date, validity date, currency, commercial reference | quote |
| Custom fields marked "printed" | custom snapshots; block "Informations complémentaires" under the header, names in the document language, at most 10 |
| Description, quantity, unit, unit price, discount, line net | lines |
| VAT breakdown | one row per code: label, base, VAT; exemption reasons below |
| Total HT, total VAT, total TTC | stored totals |
| Payment and delivery terms | quote |
| Commercial conditions | quote |
| Legal conditions | template; not editable by sales users |
| Acceptance and signature | fixed block: name, date, signature, stamp |

"Commercial reference" is read as a free reference, such as the customer's request number.

### Templates (TD-67)
Each company may have several templates, one of them the default. A template is a **set of options, never code**:
- layout: `classic` or `compact`; logo left, centre or right; accent colour (a six-digit colour, refused if the contrast is too low);
- optional columns and blocks: unit, line discount, commercial reference, signature block;
- texts per document language: introduction, commercial conditions, legal conditions, footer.

Texts are plain text and are printed as text. HTML, CSS, scripts, links to external images and formulas are not supported. Parties, number, dates, VAT breakdown and totals cannot be hidden. A new layout is a product change.

### Logo (TD-68)
`docs/SECURITY.md` asks uploads to be validated by type and size, quarantined and scanned for malware.

| Point | Rule |
|---|---|
| What the user may choose | PNG or JPEG. SVG is refused, because it can contain scripts |
| Conversion | the browser redraws the image and sends a PNG, at most 1,000 × 1,000 pixels. This also removes data such as a photo's location |
| What the server accepts | PNG only, at most 512 KB, at most 1,000 × 1,000 |
| Server check | our own strict reader: signature, block order and checksums, one image. It keeps only the blocks needed to show the picture and drops all others; anything after the end is refused. The server never decodes pixels, so no image library is needed |
| Storage | in the database: company isolation, backup and restore then apply without extra work |
| Delivery | same origin, signed-in users with `crm.quotes.read` in that company, fixed `image/png`, `nosniff` |
| Quarantine | the file is stored only after every check has passed; before that it exists only in memory |
| Malware scan | not included: **O-18** |

### PDF and printing (O-15, decided)
The document is a print page that the browser saves as PDF: no dependency, correct Arabic, works on-premises. The frozen content in the database is the reference, so the same quote always prints the same data. Page numbers depend on the browser, and no file is kept on the server.

D-42 asks for customisable PDF templates. The options above meet this without a server-made PDF. If one is needed later, for example to send quotes by e-mail, it is a new decision: QuestPDF's licence depends on revenue and iText is AGPL (both on the avoid list of `docs/DEPENDENCIES.md`), and a headless browser is a heavy component to install and patch.

## 7. Migration plan
Two migrations, after opportunities:
1. `CrmDocumentSettings`: tax codes, rates, exemption reasons, document settings, templates, files, number formats and counters.
2. `CrmQuotes`: quotes, lines, VAT totals, immutability trigger.

Constraints: composite keys (including lines to quotes); state against number, date and snapshots; amounts and percentages; 0% for codes that are not taxable; reset against date part; one default code and one default template at most; one draft revision per chain. Indexes: `(company_id, status, valid_until)`, `(company_id, account_id)`, `(company_id, opportunity_id)`, `(company_id, owner_id)`, `(company_id, root_quote_id, revision)`, search. Neither migration contains VAT data. Rollback: drop the tables; issued quotes would be lost, so after first real use the rollback is a restore (PP-04).

## 8. Screens
- **Quotes list** with status, expiry and total; "Awaiting an answer" preset. Only the latest version of a chain is shown by default.
- **Quote editor**, full page: header, lines, discounts, terms, totals. Totals come from `/calculate` after a short pause; the last ones are greyed meanwhile. A line with a code that needs a reason shows the reason list. Lines can be added, moved with buttons and removed by keyboard. At 390 px each line is a card and the total TTC stays visible.
- **Quote page** with status, actions, version history and "Print / save as PDF".
- **Print page**, A4, in the document language, with page breaks that do not cut a line; "BROUILLON", "DÉMONSTRATION", "ANNULÉ" or "REMPLACÉ" where it applies. Amount format as D-28.
- **Settings › Quotes**: issuer; VAT codes with their rate history; exemption reasons; calculation, with the worked example recomputed live; numbering with a preview; templates with a preview and the logo; currencies. A checklist shows what is missing or provisional before the first issue.
- States, languages, right-to-left layout and widths: shared §11. The document language is independent of the interface language.

## 9. Edge cases
- Two users issue two quotes at once → consecutive numbers. The same quote issued twice → one number, the other 409.
- A VAT code is archived, or has no rate yet on the issue date → issue refused, line highlighted.
- A rate starts tomorrow, and the quote is issued today and accepted next week → it keeps today's rate. Whether that is acceptable is a question for the accountant.
- EXO and TVA20 on one quote with a 100% discount → total zero, both rows still shown.
- Two EXO lines with different reasons → one VAT row, both reasons printed.
- An amount discount larger than the subtotal after a line was removed → 400.
- The allowed decimals are reduced while drafts exist → each affected draft shows an error on its line when saved; nothing is rounded silently.
- An issue at 23:59:59 on 31 December → year of the business date.
- A customer, template, logo or VAT code changes after issue → the document does not change.
- Mixed Arabic and French descriptions, long words, 100 lines → no overflow in print.
- A renamed SVG, a PNG with extra data, a PNG that announces a huge size → refused, nothing stored.

## 10. Fixtures and acceptance tests
Fixtures: the four codes loaded from the starter file, an exemption reason "Motif d'exonération (démo)", a code with two successive rates, a fictional issuer with ICE `000000000000001`, a generated logo, the worked example, and a table of calculation cases to be agreed with the accountant.

| ID | Scenario | Level |
|---|---|---|
| AT-M2-601 | Worked example and the accountant's cases, to the cent | unit |
| AT-M2-602 | Generated cases, all nine combinations: shares sum to the discount; bases sum to total HT; no negative base | unit |
| AT-M2-603 | Client totals ignored; JSON numbers and extra decimals refused; stored totals equal recalculated ones | integration |
| AT-M2-604 | 50 parallel issues, some forced to fail → numbers consecutive, no gap, no duplicate | integration |
| AT-M2-605 | First issue of a period in parallel; two companies have independent counters | integration |
| AT-M2-606 | State table × roles; expired or superseded quote cannot be accepted | API-authz |
| AT-M2-607 | After issue: customer, issuer, rate, template and logo changes do not alter the document; raw update of a line or snapshot refused by the database | integration |
| AT-M2-608 | Contact, opportunity, VAT code, reason, template or logo of another company → 400 or 404 | integration |
| AT-M2-609 | Copy → new draft, no number, current rates, linked to the source | integration |
| AT-M2-610 | Body of 100 Arabic lines accepted; above 256 KB refused | integration |
| AT-M2-611 | Create, issue, print preview, accept; fr and ar; document in each language | e2e |
| AT-M2-612 | Rate by date: the day before, the day of and the day after a change; a used rate cannot change | unit + integration |
| AT-M2-613 | Rate changes between save and issue → 409 `quote-totals-changed`, no number used | integration |
| AT-M2-614 | EXO and HORS stay separate in totals, API and document; a missing required reason blocks the issue | integration + e2e |
| AT-M2-615 | Three-method example above; half-cent cases for each mode | unit |
| AT-M2-616 | Every issued quote recalculated from its snapshot gives its stored totals | integration |
| AT-M2-617 | A new database contains no VAT code or number format; the starter needs the explicit option and marks rows provisional; running it twice changes nothing | integration |
| AT-M2-618 | `live` mode with an unconfirmed value → issue refused; `synthetic` → issued with the demo mark; missing setting behaves as `live` | integration |
| AT-M2-619 | Number formats: each component, refused reset combinations, prefix change mid-year, 99,999 → 100,000, sorting | unit + integration |
| AT-M2-620 | Cancelled number never given again; counter cannot be lowered through the API | integration |
| AT-M2-621 | Revision: same number, next index, original superseded in the same transaction; one draft per chain; history complete | integration |
| AT-M2-622 | Accept the original and issue its revision in parallel → exactly one succeeds | integration |
| AT-M2-623 | Template text with HTML and scripts is printed literally; mandatory blocks cannot be hidden | e2e |
| AT-M2-624 | Logo: SVG, JPEG bytes, trailing data, wrong checksum, too large → refused; metadata blocks removed; other company → 404 | integration |
| AT-M2-625 | Print page contains every item of the content table, in fr, en and ar | e2e |
| AT-M2-626 | Sage X3 and Sage 100 cases match the documented combination | unit, data from the sandbox (D-05) |

## 11. Open decisions

| # | Question | Options | Recommendation | Who |
|---|---|---|---|---|
| **O-17** | How is a revision numbered? | A. same number with "rév. 1" · B. a new number each time | **A**: the customer recognises the quote, and the history is clear. B uses the normal counter | owner, confirmed by the accountant |
| **O-18** | May the logo be accepted without a malware scanner? | A. yes, with the strict PNG check, for administrators only · B. add a scanner such as ClamAV (an extra component to run; licence to verify) | **A**, as a written exception to `docs/SECURITY.md`, reviewed by `security-reviewer`; a scanner comes with real file storage (GED). Until that review of the implementation, the upload stays off in `live` mode | owner |

**For the accountant (D-12, gate PP-18):**
1. VAT codes, rates, start dates and earlier rates.
2. Exemption and out-of-scope wording; when a reason is required; whether out-of-scope amounts belong in total HT.
3. The default method, checked on the worked example; rate by issue date when a rate changes during the validity period.
4. Number format, yearly restart, revision numbering.
5. The document content. The owner names Articles 99, 145 and 211 of the General Tax Code as references. We could not read their official text ([2026 edition](https://www.finances.gov.ma/Publication/dgi/2025/CGI-2026-FR.pdf), not reachable from our tools), so this file does not say what they require, nor whether they apply to a quote.

Decided earlier: O-07, O-08, O-10 and O-15 (D-41, completed by D-42).
