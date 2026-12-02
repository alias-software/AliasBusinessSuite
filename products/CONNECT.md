# Alias CONNECT — V1 scope
Goal: ERP-independent integration.
## Proposed MVP
REST/SOAP adapters, read-only SQL, mapping, schedules, job history, retries, mock adapter; Sage X3/100 first, Intacct discovery.
## Acceptance scenarios
Sync synthetic contacts twice without duplicates; recover timeout; redact credentials; prove sandbox read on supported interface.
## Out of scope for V1
Arbitrary scripts, production writes and unsupported APIs.
## Implementation requirements
Follow shared architecture, security, UI, licensing and release gates. Before coding propose domain entities, permissions matrix, API contracts, state transitions, data ownership, migration plan, screen inventory, edge cases and test fixtures. Validate with product owner; no guessing ERP field mappings or inventing customer requirements. Use synthetic data. Record open decisions, effort and pilot criteria in STATUS.md.

## CLI and MCP (D-24, D-25, ADR-0013 accepted)
`aliasctl connect <resource> <action>` (`Alias.Connect.Cli` → `aliasctl-connect`) targets the product host that embeds Connect: connections (non-secret settings only — secrets are referenced, never printed or passed as arguments), sync start/status/history, dead letters. Same permissions (e.g. `connect.sync.run`), company isolation and audit as the API. MCP (`Alias.Connect.Mcp`): read-only status tools first (e.g. sync status); no tool exposes credentials, raw ERP queries or ERP writes. Timing: with the Core/CRM admin CLI after M1.
