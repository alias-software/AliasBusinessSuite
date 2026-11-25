# Alias CORE — V1 scope
Goal: Shared foundation.
## Proposed MVP
Identity, RBAC, company scope, audit, notifications, licensing, translations, settings, backup hooks.
## Acceptance scenarios
Create companies A/B and users; deny cross-company access; audit changes; verify signed license and translations.
## Out of scope for V1
Full generic platform, SSO federation until needed.
## Implementation requirements
Follow shared architecture, security, UI, licensing and release gates. Before coding propose domain entities, permissions matrix, API contracts, state transitions, data ownership, migration plan, screen inventory, edge cases and test fixtures. Validate with product owner; no guessing ERP field mappings or inventing customer requirements. Use synthetic data. Record open decisions, effort and pilot criteria in STATUS.md.
