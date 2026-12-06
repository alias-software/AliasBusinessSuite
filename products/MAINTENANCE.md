# Alias MAINTENANCE — V1 scope
Goal: GMAO.
## Proposed MVP
Assets, preventive schedules, work orders, interventions, spare parts references, costs.
## Acceptance scenarios
Scheduled work order created once; technician completes it; maintenance cost reconciles.
## Out of scope for V1
Predictive maintenance and IoT.
## Implementation requirements
Follow shared architecture, security, UI, licensing and release gates. Before coding propose domain entities, permissions matrix, API contracts, state transitions, data ownership, migration plan, screen inventory, edge cases and test fixtures. Validate with product owner; no guessing ERP field mappings or inventing customer requirements. Use synthetic data. Record open decisions, effort and pilot criteria in STATUS.md.

## CLI and MCP (D-24, D-25, ADR-0013 accepted)
Architectural requirement: `aliasctl maintenance …` admin and approved end-user commands via the public API with the same permissions, company isolation and audit. Optional MCP module (off by default, `mcp` licence): read-only first, each write separately approved, PP-11 applies. Delivered within the Maintenance milestone; never delays the pilot.
