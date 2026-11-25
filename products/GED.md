# Alias GED — V1 scope
Goal: Document management.
## Proposed MVP
Upload, metadata, indexing, search, versions, permissions, OCR jobs, retention, links to ERP records.
## Acceptance scenarios
Upload valid PDF; reject malicious/oversized files; retrieve permitted versions; recover OCR failure; enforce access.
## Out of scope for V1
Qualified signatures and complex retention automation.
## Implementation requirements
Follow shared architecture, security, UI, licensing and release gates. Before coding propose domain entities, permissions matrix, API contracts, state transitions, data ownership, migration plan, screen inventory, edge cases and test fixtures. Validate with product owner; no guessing ERP field mappings or inventing customer requirements. Use synthetic data. Record open decisions, effort and pilot criteria in STATUS.md.
