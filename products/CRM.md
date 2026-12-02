# Alias CRM — V1 scope
Goal: First commercial product.
## Proposed MVP
Accounts, contacts, leads, opportunities, pipeline, tasks, activities, quotes, dashboard, search, CSV import/export, ERP customer sync.
## Acceptance scenarios
Lead converts to opportunity and customer; pipeline stage history and permissions verified; duplicate sync prevented; quote totals correct.
## Out of scope for V1
Marketing automation, advanced forecasting, email campaigns.
## Implementation requirements
Follow shared architecture, security, UI, licensing and release gates. Before coding propose domain entities, permissions matrix, API contracts, state transitions, data ownership, migration plan, screen inventory, edge cases and test fixtures. Validate with product owner; no guessing ERP field mappings or inventing customer requirements. Use synthetic data. Record open decisions, effort and pilot criteria in STATUS.md.

## CLI and MCP (D-24, D-25, ADR-0012, ADR-0013 accepted)
`aliasctl crm <resource> <action>` (`Alias.Crm.Cli` → `aliasctl-crm`, shipped with CRM): administrator commands after M1 (import/export, Connect sync, health); end-user commands only for CRM V1 features once each is approved and its API exists. Same API, validation, permissions, company isolation, licence and audit as the web app; JSON output follows the OpenAPI DTOs. MCP (`Alias.Crm.Mcp`): first read-only tools in February 2027 if capacity allows, else right after CRM V1 (D-19); off by default, `mcp` licence module, write tools only after separate owner approval; PP-11 before customer data reaches external AI assistants. Neither may delay the CRM pilot or its gates.
