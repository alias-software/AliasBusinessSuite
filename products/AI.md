# Alias AI — V1 scope
Goal: Existing Alias AI initiative.
## Proposed MVP
Preserve separate repository; read-only X3 SOAP/SQL, contextual knowledge, safe patch proposals, Skills Studio, Code Workspace, gateway, budgets/audit.
## Acceptance scenarios
Verify read-only access, budget limits and no unauthorized execution; review existing roadmap before changes.
## Out of scope for V1
Unapproved autonomous deployment or rewrite.
## Implementation requirements
Follow shared architecture, security, UI, licensing and release gates. Before coding propose domain entities, permissions matrix, API contracts, state transitions, data ownership, migration plan, screen inventory, edge cases and test fixtures. Validate with product owner; no guessing ERP field mappings or inventing customer requirements. Use synthetic data. Record open decisions, effort and pilot criteria in STATUS.md.

## CLI and MCP (D-24, D-11)
**Evaluate in the May 2027 integration review per D-11.** Alias AI stays independent: no rewrite, no mandatory dependency on Core; any CLI/MCP alignment with ADR-0013 conventions (grammar, exit codes, JSON envelope, auth, audit) is assessed against its existing repository and roadmap first. The May 2027 review also reconsiders an MCP gateway (ADR-0012 option 2). PP-11 applies to any customer data reaching external AI assistants.
