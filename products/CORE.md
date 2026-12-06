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

## CLI and MCP (D-24, D-25, ADR-0013 accepted)
Core owns the shared foundations: `Alias.Core.Cli` and the `aliasctl` dispatcher (login via PKCE/device code, OS credential store, profiles, output/exit codes, fr/en/ar, plugin signature verification), the embedded OAuth authorization server and user-bound personal access tokens, and `Alias.Core.Mcp` (ADR-0012). Administrator commands `aliasctl core …` (`aliasctl-core`) cover users, roles and memberships, companies, sessions and tokens, licence status/import, audit read, settings, health and diagnostics — through the public API with the same permissions, company isolation and audit. Infrastructure commands (role provisioning, migration, backup/restore, key rotation) stay local to each product host and are separately authorized (PP-15). Core admin operations are not exposed through MCP in V1. Timing: after M1, with the CRM admin CLI.
