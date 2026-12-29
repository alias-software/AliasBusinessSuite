# Decisions D-28 to D-47

Compiled on 2026-12-29 from [STATUS.md](../../STATUS.md), ADRs and design documents. Earlier decisions: [2026-11-25-owner-decisions.md](2026-11-25-owner-decisions.md). The Control Room was not read by the compiler; the owner's answers of 2026-12-29 were relayed by the lead.

"Lead" means the Claude lead agent, deciding under the autonomy the owner granted. STATUS entries are named by their date or heading.

| ID | Date | Who | Decision | Recorded in |
|---|---|---|---|---|
| D-28 | 2026-12-05 | Lead, delegated by the owner | Amounts use `MAD` with locale separators; bottom tab bar on mobile; search, notifications and ERP card come with their APIs; new gate PP-16 for signed release artefacts. | STATUS 2026-12-05; docs/design/TOKENS.md |
| D-29 | 2026-12-06 | Lead, then approved by the owner | EX-04 extended to CVE-2026-137197 (cross-spawn, dev only). Accepting a new HIGH finding needs the owner. EX-04 was later removed (#15). | STATUS 2026-12-06 |
| D-30 | 2026-12-08 | Owner | ADR-0014 accepted, with the gate "no mock adapter assembly in production artefacts". | [ADR-0014](../adr/0014-connect-adapter-composition.md); STATUS "Open decisions" |
| D-31 | 2026-12-08 | Owner | Interim until legal review: email and phone masked in audit values, other fields in clear; client IP truncated to /24 and /48. | STATUS "Open decisions" |
| D-32 | 2026-12-08 | Owner (M1 only) | Memberships skip the per-company read filter; TypeScript client generation deferred to M2, with a contract test instead. | STATUS "Open decisions"; ADR-0004 and ADR-0008 notes |
| D-33 | 2026-12-18 | Owner | M1 missed 15 Dec. Full scope kept; target 8 Jan 2027, hard stop 15 Jan 2027. | STATUS "Open decisions" |
| D-34 | 2026-12-22 | Lead | Every server `messageKey` is dotted snake_case, field-level keys included. | STATUS 2026-12-22 evening |
| D-35 | 2026-12-26 | Lead | Faster process, gates unchanged: Lows to backlog, one re-review pass, lead triages scans, pitfalls checklist, CRUD template, batched design, parallel tracks. | STATUS; [PITFALLS.md](../milestones/PITFALLS.md) |
| D-36 | 2026-12-26 | Owner | Five audit residual risks of T04 accepted for M1 only; revisit before any internet-facing release. | STATUS; T04 handover |
| D-37 | 2026-12-26 | Lead | Answers on T05: audit error shape, deny-by-default 403 for unknown paths, 404 without a denial row for cross-company reads. | STATUS |
| D-38 | 2026-12-26 | Lead | Answers on T06b (endpoints, limits, audit). Item 4 replaced by D-43. | [T06b brief](../milestones/M1-tasks/T06b-connect-endpoints.md) "Lead decisions"; STATUS |
| D-39 | 2026-12-26 | Lead | Format-character rules per account field; the Connect port applies the same rules; refused ERP records go to dead letters. | STATUS |
| D-40 | 2026-12-26 | Owner | Account codes are case-insensitive within a company. | STATUS; D40 handover; docs/design/crm |
| D-41 | 2026-12-26 | Owner | CRM V1 design pack validated; O-01 to O-16 decided as recommended. | STATUS; [00-overview.md](../design/crm/00-overview.md) |
| D-42 | 2026-12-26 | Owner | Moroccan accounting and privacy requirements supplied; build without waiting; defaults for development and synthetic data only; D-12 validation stays mandatory. | STATUS; docs/design/crm 16 and 20; REVIEW-GATES §7 |
| D-43 | 2026-12-26 | Lead | The sync "started" audit row is written in the transaction that creates the run, before any ERP call. | STATUS |
| D-44 | 2026-12-26 | Owner | Revised quotes keep their number; logo upload exception (PNG, admins); audit rows never edited, only expired periods deleted (ADR-0006 amendment still to be shown); gates PP-18 to PP-20. | STATUS; docs/SECURITY.md; REVIEW-GATES §7 |
| D-45 | 2026-12-26 | Owner | Custom fields added to CRM V1. | STATUS; [21-custom-fields.md](../design/crm/21-custom-fields.md) |
| D-46 | 2026-12-26 | Owner | Custom fields design approved with added requirements; security and quality are not reduced for the date. | STATUS; 21-custom-fields.md |
| D-47 | 2026-12-29 | Owner | Other products: "Decide around 1 February, with a measured pace". Until then work continues on CRM, no other product starts, and ROADMAP.md is unchanged. | STATUS; Control Room card (relayed by the lead) |

No number from 28 to 47 is without a source.

## Owner actions answered the same day (not D numbers)

| ID | Date | Owner's answer | Record |
|---|---|---|---|
| A-05 | 2026-12-29 | "i ll provide sage x3 access and for sage 100 i ll install it later basically if sage x3 work through api then sage 100 will work so we need only one test which is sage x3" | X3 sandbox first; access still to come (due 15 Jan). Sage 100 later. Lead's note to the owner: an X3 test does not prove Sage 100 (web services against Objets Métiers), so Sage 100 needs its own test before that connector is sold. No password in the Control Room or chat. |
| A-06 | 2026-12-29 | "i ll do it myself do not worry" | The owner appoints the accountant and the legal adviser (target 31 Jan). The lead prepares the question list for each. The D-42 gates stay closed until written validation. |
