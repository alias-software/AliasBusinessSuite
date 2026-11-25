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
