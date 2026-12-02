# Alias HR — V1 scope
Goal: Employee self-service.
## Proposed MVP
Employee records, leave requests, balances, documents, manager approval.
## Acceptance scenarios
Leave balance and approvals correct; confidential records isolated.
## Out of scope for V1
Payroll and biometrics.
## Implementation requirements
Follow shared architecture, security, UI, licensing and release gates. Before coding propose domain entities, permissions matrix, API contracts, state transitions, data ownership, migration plan, screen inventory, edge cases and test fixtures. Validate with product owner; no guessing ERP field mappings or inventing customer requirements. Use synthetic data. Record open decisions, effort and pilot criteria in STATUS.md.

## CLI and MCP (D-24, D-25, ADR-0013 accepted)
Architectural requirement if HR proceeds (stretch goal): `aliasctl hr …` admin and approved end-user commands via the public API with the same confidentiality rules, strict field-level and role-based access controls, permissions, company isolation and audit. No HR MCP until a dedicated legal and security review is completed (D-25 O-10; employee data under Law 09-08/CNDP); PP-11 applies in any case.
