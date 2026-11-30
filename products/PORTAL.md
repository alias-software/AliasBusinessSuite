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

## CLI and MCP (D-24, ADR-0013 proposed)
Architectural requirement: `alias portal …` administrator commands via the public API (portal accounts, access, document exchange administration) with the same permissions, company isolation and audit. CLI/MCP access for external customer/supplier users is an open owner decision (ADR-0013 O-10; recommendation: none in V1). Optional MCP module (off by default, `mcp` licence): read-only first, PP-11 applies. Delivered within the Portal milestone; never delays the pilot.
