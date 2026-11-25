# Gap analysis — Core, Connect, CRM

Date: 2026-11-25. Sources: CLAUDE.md, START.md, README.md, docs/*.md, products/CORE.md, CONNECT.md, CRM.md.

## 1. What the specifications provide
- Clear guardrails: stack baseline, security baseline, quality gates, commercial model, roadmap, Claude-only workflow.
- Product specs are **scope outlines (~900 bytes each)**: goal, MVP bullet list, 3–4 acceptance scenarios, out-of-scope, and a list of design artefacts that must be produced before coding.

## 2. What is missing (spec gaps)

| Area | Gap | Effect | Resolution path |
|---|---|---|---|
| All products | No domain entities, permissions matrix, API contracts, state transitions, screen inventory, fixtures (each spec demands these "before coding") | Cannot implement beyond a thin slice without inventing requirements | `feature-design` skill → design pack per feature, validated by product owner |
| Core | Role catalogue undefined (which roles exist, per company or per tenant) | RBAC design | Proposed minimal roles for M1 (ADR-0005); validate |
| Core | Tenant vs company semantics not defined beyond "distinguish" | Data model, licensing | ADR-0004 proposes definitions |
| Core | Notifications, settings, backup hooks: no behaviour defined | Later Core work | Deferred to after M1; design pack needed |
| Core | Licensing: format, activation flow, grace period, revocation unspecified in detail | Commercial | ADR-0010 (Proposed), implement M2 |
| Connect | Sage X3 / Sage 100 / Intacct: versions, editions, hosting (on-prem vs cloud), supported interfaces, sandbox access — all unknown | **January roadmap goal at risk** | Open decision D-05; request sandbox access now |
| Connect | Customer field mapping ERP ↔ CRM unknown (must not be guessed) | ERP sync | Mapping workshop with product owner + sandbox inspection |
| Connect | Job runner choice (durable jobs, DLQ) | Architecture | Decide in M2 ADR; M1 uses in-process run with persisted run record |
| CRM | Account/contact field list, Moroccan identifiers (ICE, RC, IF, Patente), address model | Data model | M1 uses a minimal field set (D-10) |
| CRM | Pipeline stages configurable or fixed? quote numbering, taxes (TVA rates), currencies, discounts, PDF quote template | CRM V1 scope (Feb) | Design pack + pilot interviews |
| CRM | Dashboard KPIs undefined | CRM V1 | Pilot interviews |
| CRM | CSV import rules (dedupe keys, error handling) undefined | CRM V1 | Design pack |
| UI/UX | Final tokens, logo, typography (Latin + Arabic font) not approved | Screens | Draft in M1; approval of representative screens at end of M1 |
| Quality | No performance workload/SLA defined | Release gate | Define before CRM pilot (Feb) |
| Security | MFA scope ("privileged accounts") not defined; password policy; session lifetime | Auth | Proposed defaults in ADR-0005 |
| Legal | Law 09-08 / CNDP declarations, cross-border transfer (cloud hosting outside Morocco), DPA templates | Commercial launch; hosting choice | Legal review (D-12) |
| Commercial | Edition contents (Essential/Professional/Enterprise), pricing deferred | Licensing entitlements schema | Entitlement format supports module flags now; contents later |
| Operations | Hosting provider, regions, backup RPO/RTO, support hours | Deployment ADR | D-07 |

## 3. Open decisions (owner: product owner unless stated)

> **Update 2026-11-25:** the owner answered every item below. Current status and content: [docs/decisions/2026-11-25-owner-decisions.md](../decisions/2026-11-25-owner-decisions.md). Still open: D-05 (versions, licensing, sandbox), D-07 (region, after legal review), D-11 (repo inspection). The list below is kept as the original question set.

Blocking M1 start (asked in the approval request):
- **D-01** Approve architecture baseline ADR-0001…0009 (stack, repo structure, tenancy, identity, audit, integration boundary, API contracts, i18n).
- **D-02** Approve M1 scope, dates and acceptance tests (docs/milestones/M1-crm-vertical-slice.md).
- **D-03** Approve Claude tooling: plugins/MCP to enable, global LSP installs (docs/CLAUDE-TOOLING.md).
- **D-04** Git housekeeping: rename `master`→`main`, first commit of the spec pack + Claude config.

Needed by date (not blocking M1):
- **D-05** ERP access: which Sage X3 version (and whether its web services/REST API are licensed), which "Sage 100" product/edition and version, Intacct account — and sandbox credentials for each. *Needed by mid-December for the January roadmap.*
- **D-06** Team capacity and budget: number of human developers/reviewers, weekly hours, Claude usage budget. The roadmap ships 6 production products + 5 pilots in 7 months; with one human owner this is the largest schedule risk.
- **D-07** Hosting and tenancy for cloud: provider and region (Morocco vs EU — affects CNDP cross-border rules), single-tenant stack per customer (proposed) vs shared multi-tenant.
- **D-08** Private repository host + CI: GitHub private (recommended; Actions + branch protection) vs Azure DevOps vs GitLab. Until chosen, CI runs locally via scripts.
- **D-09** Pilot customers for CRM (names not needed by Claude; needed: count, sector, ERP, users, data volumes).
- **D-10** CRM account minimal fields for M1 (proposal in milestone doc: name, code, ICE optional, email, phone, city, country, ERP external ref).
- **D-11** Existing Alias AI and Alias PB repositories: location, stack, interfaces to Core (later).
- **D-12** Legal review for Law 09-08/CNDP and third-party license review before launch.
- **D-13** Docker Desktop licensing for ALIAS's company size, or alternative engine.
- **D-14** Brand assets: logo, final colours, fonts (Arabic-capable).

## 4. Schedule risk assessment (honest view)
- M1 (two weeks) is achievable for the defined thin slice.
- "CRM V1 pilot and release gate" in **February 2027** requires: full Core minimum (licensing, MFA), Connect with a real Sage read in sandbox, and the full CRM MVP (leads, opportunities, pipeline, tasks, activities, quotes, dashboard, search, CSV, ERP sync). That is roughly 8–10 weeks of work after M1 **if** ERP sandbox access and design-pack validation are not blocking. Treat February as at-risk until D-05 and D-06 are resolved.
- Per ROADMAP.md: if behind, cut scope or defer products, never skip gates.
