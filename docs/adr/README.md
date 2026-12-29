# Architecture Decision Records

Procedure: ADR-0001 and the `adr` skill. Template: [TEMPLATE.md](TEMPLATE.md). Only the product owner moves an ADR to Accepted.

Tags used in ADRs: **[M1]** = implemented and tested in M1; **[PP-xx]** = mandatory pre-production gate, registered in [../REVIEW-GATES.md](../REVIEW-GATES.md) §7.

| # | Title | Status |
|---|---|---|
| 0001 | [Record architecture decisions](0001-record-architecture-decisions.md) | Accepted 2026-11-25 |
| 0002 | [Repository and module structure](0002-repository-and-module-structure.md) | Accepted 2026-11-25 (with D-01 corrections) |
| 0003 | [Technology stack and versions](0003-technology-stack-and-versions.md) | Accepted 2026-11-25 |
| 0004 | [Tenancy and company scope](0004-tenancy-and-company-scope.md) | Accepted 2026-11-25 (with D-01 corrections) |
| 0005 | [Identity, authentication and authorization](0005-identity-authentication-authorization.md) | Accepted 2026-11-25 (with D-01 corrections) |
| 0006 | [Audit trail and database privileges](0006-audit-trail.md) | Accepted 2026-11-25 (with D-01 corrections) |
| 0007 | [ERP integration boundary (Connect)](0007-erp-integration-boundary.md) | Accepted 2026-11-25 (with D-01 corrections) |
| 0008 | [API contracts, errors and data conventions](0008-api-contracts-and-errors.md) | Accepted 2026-11-25 (with D-01 corrections) |
| 0009 | [i18n, RTL and design system foundation](0009-i18n-rtl-and-design-system.md) | Accepted 2026-11-25 (tokens remain draft until screen approval) |
| 0010 | [Licensing entitlements](0010-licensing-entitlements.md) | Proposed (implementation M2) |
| 0011 | [Hosting and deployment](0011-hosting-and-deployment.md) | Proposed (region open until legal review) |
| 0012 | [MCP servers for ALIAS products](0012-mcp-servers-for-products.md) | Accepted in principle 2026-11-28 (D-19; read-only first); extended by ADR-0013 (accepted 2026-11-30) |
| 0013 | [CLI and MCP compatibility for every ALIAS product](0013-cli-and-mcp-for-every-product.md) | Accepted 2026-11-30 (D-25, with changes; requirements from D-24; implementation after M1) |
| 0014 | [Connect adapter naming, host composition and mock-adapter gating](0014-connect-adapter-composition.md) | Accepted 2026-12-08 (D-30); amends ADR-0007 and the ADR-0002 dependency rules |
