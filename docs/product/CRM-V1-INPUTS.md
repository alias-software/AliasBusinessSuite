# CRM V1 planning inputs (from D-09, 2026-11-25)

Status: provisional planning inputs. **Not M1 scope.** Actual pilot customers and their requirements are confirmed before deployment. February 2027 remains the initial CRM pilot target.

## Pilot profiles (provisional, not confirmed customers)
| # | Profile | ERP | Users | Customer accounts | Contacts |
|---|---|---|---|---|---|
| P1 | Manufacturing | Sage X3 V12 | 15–30 | 10,000 | 30,000 |
| P2 | Distribution / wholesale | Sage 100 | 5–15 | 5,000 | 15,000 |
| P3 | Services, no ERP (standalone CRM) | none | 5–10 | 2,000 | 5,000 |

## CRM V1 capabilities required by the owner
- Configurable sales pipeline stages
- Multiple sales representatives and teams
- Customer and prospect management
- Activities, tasks and follow-up reminders
- Commercial quotations with configurable taxes, discounts, currencies and numbering
- Sales dashboards and KPIs
- Excel/CSV import and export
- ERP customer synchronisation
- Standalone operation with no ERP dependency
- Multi-company management
- French, English and Arabic RTL

Each capability still needs a design pack (`feature-design` skill) validated by the owner before implementation. Note: "Excel import/export" requires a licence-compatible spreadsheet library (EPPlus ≥5 is excluded — see DEPENDENCIES.md avoid list); quotation PDFs require a licence review of the PDF library.

## Performance baseline (synthetic data, to validate against deployment hardware and pilot needs)
| Dataset | Volume |
|---|---|
| Customer accounts | 100,000 |
| Contacts | 300,000 |
| Opportunities | 100,000 |
| Quotations | 100,000 |
| Activity records | 1,000,000 |
| Concurrent active users | 50 |

Targets under an agreed test workload: standard API reads **p95 < 500 ms**; dashboard load **< 3 s**. The `performance` agent defines the workload model and hardware profile in docs/performance/ before the CRM release gate.

## Optional: read-only CRM MCP (D-19 / ADR-0012)
Planned within CRM V1 after the core features, if capacity allows (else immediately after V1). Proposed acceptance criteria for its design pack:
- AT-MCP-01 Module disabled by default; endpoints not served without the `mcp` entitlement and tenant-admin enablement.
- AT-MCP-02 Unauthenticated, expired or revoked token → refused and audited.
- AT-MCP-03 Permission parity: for every tool, a user gets exactly what the REST API gives them; a missing permission → denied and audited.
- AT-MCP-04 Company isolation: another company's object → not found; company switch validated per call.
- AT-MCP-05 Every invocation audited (actor, channel mcp, client, tool, redacted arguments, company, outcome), no sensitive data in logs.
- AT-MCP-06 Rate limit, page size and response-size limits enforced.
- AT-MCP-07 No write tool exists (read-only release).
- AT-MCP-08 Admin can disable MCP and revoke a client or user; effect on the next call.
- AT-MCP-09 Tool list and schemas versioned; CI fails on contract drift.
