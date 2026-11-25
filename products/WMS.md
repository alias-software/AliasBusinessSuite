# Alias WMS — V1 scope
Goal: Warehouse operations.
## Proposed MVP
Barcode scanning, reception, picking, counts, transfers, lot/serial tracking, ERP sync staging.
## Acceptance scenarios
Scan receipt and count; prevent duplicate sync; reconcile quantities in sandbox.
## Out of scope for V1
Direct ERP stock writes and advanced optimization.
## Implementation requirements
Follow shared architecture, security, UI, licensing and release gates. Before coding propose domain entities, permissions matrix, API contracts, state transitions, data ownership, migration plan, screen inventory, edge cases and test fixtures. Validate with product owner; no guessing ERP field mappings or inventing customer requirements. Use synthetic data. Record open decisions, effort and pilot criteria in STATUS.md.
