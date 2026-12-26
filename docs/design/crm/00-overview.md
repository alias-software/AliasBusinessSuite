# Alias CRM V1 — Overview for the product owner

Status: **Validated by the product owner on 2026-12-26 (D-41): O-01 to O-16 as recommended.** O-07, O-08 and O-13 still need confirmation from the accountant and the legal adviser.

## What you will get

| Feature | In one sentence |
|---|---|
| [Customers](10-account-update.md) | Edit and archive a customer, and see everything about it on one page. |
| [Contacts](11-contacts.md) | The people at each customer. |
| [Leads](12-leads-and-conversion.md) | Possible customers. One action turns a lead into a customer, a contact and an opportunity. |
| [Opportunities](13-opportunities-and-pipeline.md) | Deals moving through stages you configure, with the history of every move. |
| [Tasks](14-tasks.md) | What to do, for whom, by when. |
| [Activities](15-activities.md) | What happened: calls, visits, meetings, notes. |
| [Quotes](16-quotes.md) | Lines, discounts, VAT, automatic number, printable document. |
| [Dashboard](17-dashboard.md) | Today's work and the state of sales. |
| [Search](18-search.md) | One box that finds everything you are allowed to see. |
| [CSV](19-csv-import-export.md) | Import with a preview of errors; export to Excel-readable files. |

**How they fit together:** a lead becomes a customer with an opportunity. The opportunity moves through the stages and carries quotes. Tasks and activities attach to any of them. The dashboard and search read them all.

**Always true:** each company sees only its own data; every change is recorded; French, English and Arabic; computer, tablet and phone; works without Sage. The common rules are in [01-shared-rules.md](01-shared-rules.md), and the build order is in [90-delivery-plan.md](90-delivery-plan.md).

## Your decisions
You can answer "all as recommended", or list the numbers you want to change. **Decide O-01 first**: everything depends on it. O-07, O-08 and O-13 also need your accountant or legal adviser; building can start without their answers.

| # | Question | Recommendation | If you choose otherwise |
|---|---|---|---|
| **O-01** | Who sees and changes records? | Everyone in the company sees all. Sales reps change their own and unassigned records; managers change all. Only managers and administrators import, export and archive customers; only administrators set VAT. | Private records for each rep are possible, but reps may then create the same customer twice without knowing. Must be decided before the start. |
| **O-02** | Sales teams? You listed them in November, but the CRM V1 scope does not. | Not in V1. Each record has a responsible person, and managers can filter by person. | Adds a medium-sized piece of work: teams, members, filters. |
| **O-03** | Are the fields for contacts, leads and opportunities right? (section 2 of each file) | Yes, minimal lists, as you did for customers. | Adding a simple field now is cheap; later it needs a database change. |
| **O-04** | When does a prospect become a customer? | When the lead is converted, as your specification says. | "Only after the first won deal" needs a prospect/customer status on each customer. |
| **O-05** | May users edit fields that come from the ERP? | No, they are locked. The next sync would erase the change. | If allowed, users will see their corrections disappear. |
| **O-06** | Default sales stages? | Qualification, Proposition, Négociation, then Gagnée or Perdue. Each company can change them. | Tell us your names. |
| **O-07** | VAT rates, rounding, exemption wording, mandatory mentions on a quote? | Your accountant confirms the list and the worked example in the quotes file. We ship no rate by default. | Another rounding method changes one component and its tests. |
| **O-08** | Quote number? | `DEV-2027-00001`, restarting each year, given when the quote is issued, without gaps. | Another format is a setting. No yearly restart is a small change. |
| **O-09** | Dashboard figures? | My tasks, new leads, open opportunities by stage, won and lost this month, quotes waiting, quotes expiring. | Each extra figure is small, except targets and forecasts, which are outside V1. |
| **O-10** | Currencies? | MAD by default, plus EUR and USD. Totals stay separate; no conversion. | Conversion needs exchange rates and a rule for their date. |
| **O-11** | Task reminders? | Inside the application: a counter and an "overdue" list. | E-mail reminders need a mail service and a notification module first. |
| **O-12** | Delete records? | Archive only. History stays, and archived records can be restored. | Real deletion breaks the history of deals and quotes. |
| **O-13** | Personal data of contacts: how long to keep it, and what to erase on request? | The audit trail notes that a name or note changed, without its content. An administrator can anonymise a contact. **Your legal adviser sets the periods**; until then, nothing is deleted automatically. | Showing names in the audit trail is possible, but they could not be removed easily later. |
| **O-14** | Import and export format? You mentioned Excel. | CSV only; Excel opens and saves it. Import creates new records and reports duplicates, but never overwrites. | Real `.xlsx` files need a library whose licence you must approve. Updating by import is a medium addition. |
| **O-15** | How is the quote PDF made? | A print page that the browser saves as PDF: free, and correct in Arabic. | A PDF made by the server needs a library or an extra component, with a licence or maintenance cost. |
| **O-16** | If time runs short, what goes first? | Search, then secondary imports and exports, then a smaller dashboard, then the board view. Never security or tests. | Give us your order. Removing quotes would save the most, but it changes your specification. |

## What you should know about the date
The roadmap aims for the CRM pilot in February 2027. **We think the full scope by the end of February is unlikely.** A demonstration on invented data can come earlier than a pilot with real customers, because a real pilot also needs:
- the security gates already planned and the legal review;
- screens to create companies, users and roles, which do not exist yet and are not in this pack.

## After your answers
We record them as numbered decisions, correct the pack, and write the tests first. No accepted architecture decision needs to change. If an answer required one, we would come back to you before building.

**Validated on 2026-12-26: all recommendations accepted (D-41).** The table above keeps the questions and the alternatives for reference.
