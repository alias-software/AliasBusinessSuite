# Alias SERVICE — V1 scope
Goal: Customer support.
## Proposed MVP
Tickets, queues, priority, assignment, SLA clocks, customer portal, knowledge base.
## Acceptance scenarios
Customer only sees own tickets; SLA escalation and history correct.
## Out of scope for V1
Telephony and advanced field dispatch.
## Implementation requirements
Follow shared architecture, security, UI, licensing and release gates. Before coding propose domain entities, permissions matrix, API contracts, state transitions, data ownership, migration plan, screen inventory, edge cases and test fixtures. Validate with product owner; no guessing ERP field mappings or inventing customer requirements. Use synthetic data. Record open decisions, effort and pilot criteria in STATUS.md.

## CLI and MCP (D-24, ADR-0013 proposed)
Architectural requirement: `alias service …` admin and approved end-user commands via the public API with the same permissions, company isolation and audit. Optional MCP module (off by default, `mcp` licence): read-only first, each write separately approved, PP-11 applies. Whether external customer-portal users get any CLI/MCP access is an open owner decision (ADR-0013 O-10). Delivered within the Service milestone; never delays the pilot.
