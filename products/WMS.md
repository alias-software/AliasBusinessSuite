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

## CLI and MCP (D-24, D-25, ADR-0013 accepted)
Architectural requirement if WMS proceeds (stretch goal): `aliasctl wms …` admin and approved end-user commands via the public API with the same permissions, company isolation and audit; no CLI path writes ERP stock directly. Optional MCP module (off by default, `mcp` licence): read-only first, each write separately approved, PP-11 applies.
