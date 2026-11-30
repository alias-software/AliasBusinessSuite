# Alias PB — V1 scope
Goal: Existing Alias PB initiative.
## Proposed MVP
Preserve offline-first Windows app; tare/gross/net, tickets, printing, local queue, ERP staging sync, immutable history.
## Acceptance scenarios
Offline weighing persists across restart; ticket prints; sync retry does not duplicate; cancellation audited.
## Out of scope for V1
Rewrite or direct ERP writes.
## Implementation requirements
Follow shared architecture, security, UI, licensing and release gates. Before coding propose domain entities, permissions matrix, API contracts, state transitions, data ownership, migration plan, screen inventory, edge cases and test fixtures. Validate with product owner; no guessing ERP field mappings or inventing customer requirements. Use synthetic data. Record open decisions, effort and pilot criteria in STATUS.md.

## CLI and MCP (D-24, D-11)
**Evaluate in the May 2027 integration review per D-11.** Alias PB stays independent: no rewrite, no mandatory dependency on Core, **full offline functionality preserved** — any CLI must work offline against the local installation, and any MCP capability must be optional and never required for weighing, tickets or sync. Alignment with ADR-0013 conventions is assessed against the existing repository first.
