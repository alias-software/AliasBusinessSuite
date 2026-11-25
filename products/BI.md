# Alias BI — V1 scope
Goal: Reporting.
## Proposed MVP
Read-only datasets, saved dashboards, filters, KPIs, exports, scheduling.
## Acceptance scenarios
Reconcile sales total with fixture; deny cross-company data; export matches filters; query timeout enforced.
## Out of scope for V1
General-purpose BI scripting and unlimited live SQL.
## Implementation requirements
Follow shared architecture, security, UI, licensing and release gates. Before coding propose domain entities, permissions matrix, API contracts, state transitions, data ownership, migration plan, screen inventory, edge cases and test fixtures. Validate with product owner; no guessing ERP field mappings or inventing customer requirements. Use synthetic data. Record open decisions, effort and pilot criteria in STATUS.md.
