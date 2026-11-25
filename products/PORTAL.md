# Alias PORTAL — V1 scope
Goal: B2B self-service.
## Proposed MVP
Customer/supplier accounts, orders, invoices, payment status, document exchange, requests.
## Acceptance scenarios
Portal user only sees permitted ERP records; stale sync indicated; upload scanned.
## Out of scope for V1
Payment processing and public marketplace.
## Implementation requirements
Follow shared architecture, security, UI, licensing and release gates. Before coding propose domain entities, permissions matrix, API contracts, state transitions, data ownership, migration plan, screen inventory, edge cases and test fixtures. Validate with product owner; no guessing ERP field mappings or inventing customer requirements. Use synthetic data. Record open decisions, effort and pilot criteria in STATUS.md.
