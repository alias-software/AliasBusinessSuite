# Leads and conversion

Status: **Validated by the product owner on 2026-12-26 (D-41): O-01 to O-16 as recommended.** O-07, O-08 and O-13 still need confirmation from the accountant and the legal adviser.

## 1. Scope and non-goals
Implements "leads" and the acceptance scenario "Lead converts to opportunity and customer".

Not included: lead scoring, web forms, automatic assignment, campaigns, undoing a conversion.

## 2. Domain entities
`crm.leads`. The field list is a proposal (**O-03**).

| Field | Type | Rules |
|---|---|---|
| `company_name` | varchar(200) | optional |
| `last_name`, `first_name` | varchar(100) | optional; **company name or last name is required** |
| `job_title` | varchar(100) | optional |
| `email`, `phone` | varchar(254), varchar(30) | optional |
| `city`, `country_code` | as accounts | country default `MA` |
| `origin` | enum | `referral`, `inbound`, `outbound`, `event`, `other`; optional |
| `description` | varchar(2000) | optional, multi-line |
| `status` | enum | `new`, `in_progress`, `converted`, `disqualified` |
| `disqualified_reason` | varchar(500) | required when disqualified, else null |
| `disqualified_at` | timestamptz | set with the reason, cleared on reopening; start of the retention period |
| `processing_restricted_at`, `marketing_objection_at`, `anonymised_at` | timestamptz | privacy marks ([privacy](20-privacy-and-retention.md) §5) |
| `owner_id` | uuid | creator by default |
| `converted_account_id`, `converted_contact_id`, `converted_opportunity_id`, `converted_at`, `converted_by` | | account, opportunity, time and user set exactly when `status = converted` |
| `custom_fields` | jsonb | [custom fields](21-custom-fields.md) |
| shared | | `version`, archive columns, `search_text`, created/updated |

`crm.opportunities.source_lead_id` has a unique index per company: the database itself refuses a second opportunity for the same lead.

## 3. Permissions, scope, audit
Own permissions: `crm.leads.read/create/update/convert/archive`.

**Conversion needs a permission for every record it touches**, checked in the service before anything is written:

| Action inside the conversion | Permission |
|---|---|
| convert the lead | `crm.leads.convert` + write rule on the lead |
| create the opportunity | `crm.opportunities.create` |
| create a customer | `crm.accounts.create` |
| use an existing customer | `crm.accounts.read` |
| create a contact | `crm.contacts.create` |
| use an existing contact | `crm.contacts.read` |

One missing → 403, one denial naming the missing permission, nothing written. A rep may convert onto a colleague's customer: the opportunity is the rep's, the customer stays the colleague's. In that case the conversion may link an existing contact but not create one, because contact writes follow the customer's owner.

Audit, all in one transaction with one correlation id: `crm.lead.converted`, `crm.opportunity.created`, and when created `crm.account.created`, `crm.contact.created`. Others: `crm.lead.created/updated/disqualified/reopened/archived/restored`.

## 4. API contract

| Method and path | Permission |
|---|---|
| `GET /crm/leads?search=&status=&ownerId=&archived=&sort=` | read; sort `-createdAt` (default), `updatedAt`, `name` |
| `GET /crm/leads/{id}`, `POST /crm/leads`, `PUT /crm/leads/{id}` | read, create, update |
| `POST /crm/leads/{id}/start`, `/disqualify`, `/reopen` | update |
| `POST /crm/leads/{id}/archive`, `/restore` | archive |
| `GET /crm/leads/{id}/conversion-candidates` | convert, and `crm.accounts.read` |
| `POST /crm/leads/{id}/convert` | table above |

Convert request:
```json
{
  "version": 3,
  "account": { "mode": "create", "name": "…", "code": "…", "ice": "…", "countryCode": "MA" },
  "contact": { "mode": "create", "lastName": "…", "email": "…" },
  "opportunity": { "title": "…", "amount": { "amount": "120000.00", "currency": "MAD" }, "stageId": "…", "expectedCloseDate": "2027-03-31" }
}
```
`account.mode` is `create` or `existing` (with `id`). `contact.mode` is `create`, `existing` or `none`. Each block to create may hold `customFields`. Answer 200: `{ leadId, accountId, contactId, opportunityId, customFieldsNotCopied }`.

Errors: 409 `lead-already-converted` with the ids of the result that the user may read; 409 `duplicate-code` with `existingAccountId` when the user has `crm.accounts.read`; 409 `record-archived` for an archived customer; the usual validation errors with paths such as `account.code`.

**Candidates.** Up to 10 customers of the company that match on code (without case), ICE, e-mail, or same normalised name, with the reason for each match, archived ones marked. The user chooses; the system never links on its own.

## 5. State transitions

| From | To | Who |
|---|---|---|
| `new` | `in_progress` | write rule |
| `new`, `in_progress` | `converted` (final) | convert |
| `new`, `in_progress` | `disqualified` | write rule, with a reason |
| `disqualified` | `in_progress` | write rule |

A converted lead is read-only and cannot be archived separately from its history; it leaves the default list.

**Retention (provisional, D-42).** An open lead without meaningful interaction for 3 years, and a disqualified lead after 12 months, are proposed for anonymisation; a person approves. A converted lead follows the contact it created. A restricted lead cannot be converted (409 `processing-restricted`). Rules: [privacy](20-privacy-and-retention.md) §5.

**How conversion stays atomic and repeatable (TD-30)**
1. Check permissions; validate the whole request.
2. Load the lead. If already converted → 409 with the existing ids.
3. **Claim it first:** save the lead with its next version. This locks the row. A second conversion waits here, then finds a new version and gets `lead-already-converted` after the re-read.
4. Create or load customer, contact and opportunity through the same services as their own screens, with the first stage history row.
5. Set the converted fields, add the audit events, commit everything together.

Any failure rolls back all of it, so there is never a customer without its opportunity. Repeats are covered three times: the idempotency key replays the same answer, the status refuses a second run, and the unique index is the last guard.

**Existing customer with the same code.** Codes ignore case (D-40). `mode: create` with `cli-1` when `CLI-1` exists gives 409 `duplicate-code`; the screen then offers "use this customer". Its data is never overwritten by lead data.

**Custom fields.** A value is copied to a created record that has a field with the same key and type. Everything else stays on the lead and is listed on the convert page and in the answer; nothing is lost silently. Existing customers and contacts are never changed. Full rule: [custom fields](21-custom-fields.md) §5 (TD-114).

The lead's activities and tasks stay linked to the lead and also get the customer's id, so they show in the customer's history.

## 6. Data ownership
CRM owns everything here. No ERP read or write. A customer created by conversion has source `manual`; it does not go to the ERP. If the same customer later arrives by sync with the same code, the M1 conflict rule applies: the record goes to the dead letters and is not linked automatically.

## 7. Migration plan
Migration `CrmLeads`, after opportunities: table, check constraints (name present, converted fields, reason), composite keys to account, contact and opportunity, plus the foreign key from `opportunities.source_lead_id`. Rollback: drop the foreign key, then the table; `source_lead_id` values remain without meaning, which the runbook must say.

## 8. Screens
- **Leads list** with status filter; "My leads" preset for reps.
- **Create/edit drawer**; **detail page** with activities and tasks.
- **Convert page**, one page with three parts:
  1. Customer: candidates first, or "new customer" prefilled from the lead.
  2. Contact: new, existing, or none.
  3. Opportunity: title, amount, stage, expected date.
  It ends with a summary of what will be created and of the custom values that stay on the lead. At 390 px the parts stack, and the button stays visible.
- **Disqualify dialog** with a reason.
- If a permission is missing, the page explains which part cannot be done and disables the button.

## 9. Edge cases
- A lead with only a person's name: the customer name must be typed.
- The first open stage no longer exists: the server uses the current first open stage when `stageId` is absent, and returns 400 when it is wrong.
- The pipeline is not configured: conversion answers 409 `pipeline-not-configured`, with a link to settings for those who may change them.
- Double click, lost connection, two tabs: one result.
- A chosen customer is archived between candidates and conversion → 409, choose again.
- An ICE already used by another customer: warning only, since several accounts may share one.

## 10. Fixtures and acceptance tests
Fixtures: a complete lead, a lead with a person only, one matching `ATL-001` in lower case, one disqualified, one in Oasis Démo.

| ID | Scenario | Level |
|---|---|---|
| AT-M2-301 | Convert with new customer, contact and opportunity → all created, linked, audited with one correlation id | integration |
| AT-M2-302 | Two parallel conversions with different keys → one result, the other 409 with the same ids; one opportunity in the database | integration |
| AT-M2-303 | Same key replayed → same answer, no new row | integration |
| AT-M2-304 | Code differing only in case → 409 with the existing id; then `existing` succeeds and leaves the customer unchanged | integration |
| AT-M2-305 | Failure injected at each step → no row left | integration |
| AT-M2-306 | Each missing permission → 403, denial, nothing written | API-authz |
| AT-M2-307 | Existing customer, contact or stage of another company → 400, nothing written | integration |
| AT-M2-308 | State table: allowed and refused transitions | unit + integration |
| AT-M2-309 | Candidates return only the active company's customers | integration |
| AT-M2-310 | Lead to won opportunity through the screens, keyboard only, fr and ar | e2e |

## 11. Open decisions
None left: **O-03** (field list) and **O-04** (a lead becomes a customer at conversion) are decided (D-41). Retention periods await D-12.
