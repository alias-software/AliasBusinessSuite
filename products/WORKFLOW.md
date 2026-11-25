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
