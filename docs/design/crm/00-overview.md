# Alias CRM V1 — Overview for the product owner

Status: **Validated on 2026-12-26 (D-41, D-42, D-44), then extended with custom fields (D-45).** Two new questions, O-20 and O-21, wait for your answer. Your accountant and legal adviser still have to confirm the provisional values before a real customer uses the product.

## What you will get

| Feature | In one sentence |
|---|---|
| [Customers](10-account-update.md) | Edit and archive a customer, and see everything about it on one page. |
| [Contacts](11-contacts.md) | The people at each customer. |
| [Leads](12-leads-and-conversion.md) | Possible customers. One action turns a lead into a customer, a contact and an opportunity. |
| [Opportunities](13-opportunities-and-pipeline.md) | Deals moving through stages you configure, with the history of every move. |
| [Tasks](14-tasks.md) and [activities](15-activities.md) | What to do, and what happened. |
| [Quotes](16-quotes.md) | Lines, discounts, several VAT codes, automatic number, revisions, printable document with your logo. |
| [Custom fields](21-custom-fields.md) | Your own fields on all of the above, added in Settings without a developer. |
| [Dashboard](17-dashboard.md) and [search](18-search.md) | Today's work, the state of sales, and one box that finds everything you may see. |
| [CSV](19-csv-import-export.md) | Import with a preview of errors; export to Excel-readable files. |
| [Privacy](20-privacy-and-retention.md) | Personal data requests, erasure approved by a person, retention periods. |

**Always true:** each company sees only its own data; every change is recorded; French, English and Arabic; computer, tablet and phone; works without Sage. Common rules: [01-shared-rules.md](01-shared-rules.md). Build order: [90-delivery-plan.md](90-delivery-plan.md).

## Custom fields: how they will work
**Your example:** open Settings, choose Quotes, add "Date de livraison" of type date, and tick "printed on the quote". It is in the quote form at once.
- **Good to know:** the type cannot be changed later, and a field is archived rather than deleted, so no information is lost.
- **Issued quotes** keep their fields exactly as they were. Changing one needs a revision.
- **Personal data:** a new field is treated as personal until you say otherwise. Please do not create fields for sensitive information, such as health, without legal advice.
- **When a lead is converted**, fields with the same name follow it. The others stay on the lead, and the screen lists them.

## New questions for you
You can answer "all as recommended". Neither blocks the start.

| # | Question | Recommendation | If you choose otherwise |
|---|---|---|---|
| **O-20** | Custom fields on each quote **line** too? | After V1. The quote itself has them in V1. | In V1, at most 3 per company: about half an accounts module more, on the work that decides the end date. |
| **O-21** | If time runs short, may custom fields on tasks and activities, then those in CSV files, wait? | Yes, right after global search in the order of cuts. The other places keep them. | Custom fields are never cut, and other features go first. |

## What you should know about the date
The roadmap aims for the CRM pilot in February 2027. Compared with the accounts module already built, the whole work is now about **15.5 times** its size. It was 10 in the first plan and 14 after your accounting and privacy requirements. We already thought the end of February unlikely; it is now more so.
- **For a demonstration on invented data: about 13 times.** Custom fields add 1.75 of it, mostly at the beginning, because every screen uses them. Adding them later would mean opening every screen again.
- **Before the first real customer**, the privacy work, the security gates and the two professional reviews are mandatory. So are screens to create companies, users and roles, which do not exist yet and are not in this pack.

## Decisions already made

| # | Decision |
|---|---|
| O-01 | Everyone in the company sees all; reps change their own and unassigned records, managers change all |
| O-02, O-03 | No sales teams in V1; field lists as proposed |
| O-04, O-05 | A prospect becomes a customer when the lead is converted; fields that come from the ERP are locked |
| O-06 | Stages: Qualification, Proposition, Négociation, Gagnée, Perdue; configurable |
| O-07 | TVA20, TVA10, EXO and HORS as provisional values, loaded on request; three rounding methods, not yet compared with Sage; accountant to confirm |
| O-08 | Number `DEV-2027-00001`, yearly restart, given at issue, no gaps; accountant to confirm |
| O-09, O-10 | Dashboard figures as proposed; MAD by default, plus EUR and USD, no conversion |
| O-11, O-12 | Task reminders inside the application; archive, not delete |
| O-13 | Your retention periods as provisional values; nothing is erased without a person's approval; legal adviser to confirm |
| O-14, O-15 | CSV only, import never overwrites; quote PDF made by the browser's print function |
| O-16 | If time runs short: search, secondary imports and exports, smaller dashboard, board view, then the discount on the whole quote |
| O-17 | A revised quote keeps its number: `DEV-2027-00001 rév. 1` |
| O-18 | Logo without a malware scan: administrators, PNG only, off for real customers until the security review |
| O-19 | Audit entries are never edited; only whole expired periods are deleted. The change to ADR-0006 will be shown to you before it applies |
| D-44 | "Validated quotation" means issued; "commercial reference" is free text; a relationship ends when the customer is archived; "tax classification" describes the VAT code |

By default, a deployment refuses to issue quotes with unconfirmed values. Demonstrations use a mode that prints "DÉMONSTRATION".
