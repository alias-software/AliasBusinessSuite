# Alias WORKFLOW — V1 scope
Goal: Approval processes.
## Proposed MVP
Versioned forms, sequential/conditional approvals, assignment, rejection, delegation, audit, notifications.
## Acceptance scenarios
Purchase request routes by amount; unauthorized approval denied; in-flight instances keep original version.
## Out of scope for V1
Arbitrary code execution and full BPMN engine.
## Implementation requirements
Follow shared architecture, security, UI, licensing and release gates. Before coding propose domain entities, permissions matrix, API contracts, state transitions, data ownership, migration plan, screen inventory, edge cases and test fixtures. Validate with product owner; no guessing ERP field mappings or inventing customer requirements. Use synthetic data. Record open decisions, effort and pilot criteria in STATUS.md.

## CLI and MCP (D-24, D-25, ADR-0013 accepted)
Architectural requirement: `aliasctl workflow …` admin and approved end-user commands via the public API with the same approval rules, delegation checks and audit (an approval through the CLI is the same audited action as in the web app). Optional MCP module (off by default, `mcp` licence): read-only first; approve/reject tools only after separate owner approval. Delivered within the Workflow milestone; never delays Workflow V1.
