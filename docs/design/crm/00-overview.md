# Alias CRM V1 — Overview for the product owner

Status: **Validated on 2026-12-26 (D-41), then completed with your Moroccan accounting and data protection requirements (D-42).** O-17 to O-19 decided as recommended (D-44). Your accountant and legal adviser still have to confirm the provisional values before a real customer uses the product.

## What you will get

| Feature | In one sentence |
|---|---|
| [Customers](10-account-update.md) | Edit and archive a customer, and see everything about it on one page. |
| [Contacts](11-contacts.md) | The people at each customer. |
| [Leads](12-leads-and-conversion.md) | Possible customers. One action turns a lead into a customer, a contact and an opportunity. |
| [Opportunities](13-opportunities-and-pipeline.md) | Deals moving through stages you configure, with the history of every move. |
| [Tasks](14-tasks.md) | What to do, for whom, by when. |
| [Activities](15-activities.md) | What happened: calls, visits, meetings, notes. |
| [Quotes](16-quotes.md) | Lines, discounts, several VAT codes, automatic number, revisions, printable document with your logo. |
| [Dashboard](17-dashboard.md) | Today's work and the state of sales. |
| [Search](18-search.md) | One box that finds everything you are allowed to see. |
| [CSV](19-csv-import-export.md) | Import with a preview of errors; export to Excel-readable files. |
| [Privacy](20-privacy-and-retention.md) | Personal data requests, erasure approved by a person, retention periods. |

**Always true:** each company sees only its own data; every change is recorded; French, English and Arabic; computer, tablet and phone; works without Sage. Common rules: [01-shared-rules.md](01-shared-rules.md). Build order: [90-delivery-plan.md](90-delivery-plan.md).

## Questions decided on 2026-12-26 (D-44): all as recommended
The amendment of ADR-0006 for O-19 is still to be written and shown to you before it applies.

| # | Question | Recommendation | If you choose otherwise |
|---|---|---|---|
| **O-17** | How is a revised quote numbered? | It keeps its number and adds the version: `DEV-2027-00001 rév. 1`. The old version stays readable, marked as replaced. | A new number for each revision: possible, but the customer sees two unrelated quotes. |
| **O-18** | The company logo is an uploaded file. Our security rules ask for a malware scan. May we do without it for the logo? | Yes: only administrators, only PNG images, strictly checked. A scanner comes later with document storage. | A scanner is an extra component to install and maintain at every customer. |
| **O-19** | The audit trail can never be changed or deleted today, but the retention rules will require removing old entries. | Never edit an entry, never write personal details in it, and delete only whole expired periods. This changes an accepted architecture decision (ADR-0006), so we would bring you the text first. | Allowing edits of single entries weakens the proof that nobody tampered with the audit trail. |

None of them blocks the start of the work.

## How your requirements were applied
- **VAT and calculation.** TVA20, TVA10, EXO and HORS are starting values that a company loads on request, marked "provisional". They are never fixed in the program. EXO and HORS stay separate on the quote. Three rounding methods are available. **We do not yet know which one matches Sage X3 or Sage 100**: it must be tested in a Sage sandbox.
- **Quote document.** Everything on your list is included. Templates are choices (logo, colour, columns, texts), and the PDF is made by the browser, as you decided (O-15).
- **Personal data.** Your periods are recorded as provisional. **Nothing is ever erased by itself**: the system proposes, a person approves. After a backup is restored, the product refuses to start until the approved erasures are applied again.
- **Safety lock.** By default, a deployment refuses to issue quotes with unconfirmed values. Demonstrations use a special mode that prints "DÉMONSTRATION".

**Four readings of your text, confirmed (D-44):** "validated quotation" means an issued quote; "commercial reference" is a free text; a customer relationship ends when the customer is archived; "tax classification" describes the VAT code (taxable, exempt, out of scope).

## What you should know about the date
The roadmap aims for the CRM pilot in February 2027. Before D-42 we already thought the full scope by the end of February unlikely. **Your requirements add about a third to the work** (from about 10 to about 14 times the accounts module), so it is now more unlikely still.
- **For a demonstration on invented data**, most of the privacy work and the logo can wait. The demonstration then grows only by about an eighth compared with the earlier plan.
- **Before the first real customer**, the rest is mandatory, with the security gates, the two professional reviews, and screens to create companies, users and roles, which do not exist yet and are not in this pack.

## Decisions already made (D-41)

| # | Decision |
|---|---|
| O-01 | Everyone in the company sees all; reps change their own and unassigned records, managers change all |
| O-02 | No sales teams in V1 |
| O-03 | Field lists as proposed |
| O-04 | A prospect becomes a customer when the lead is converted |
| O-05 | Fields that come from the ERP are locked |
| O-06 | Stages: Qualification, Proposition, Négociation, Gagnée, Perdue; configurable |
| O-07 | VAT and rounding: completed by D-42, accountant to confirm |
| O-08 | Number `DEV-2027-00001`, yearly restart, given at issue, no gaps; accountant to confirm |
| O-09 | Dashboard figures as proposed |
| O-10 | MAD by default, plus EUR and USD; no conversion |
| O-11 | Task reminders inside the application |
| O-12 | Archive, not delete |
| O-13 | Personal data: completed by D-42, legal adviser to confirm |
| O-14 | CSV only; import creates, never overwrites |
| O-15 | Quote PDF made by the browser's print function |
| O-16 | If time runs short: search, secondary imports and exports, smaller dashboard, board view, then the discount on the whole quote |
