---
name: feature-design
description: Use before implementing any ALIAS product feature (Core, Connect, CRM or later products). Produces the design pack every products/*.md spec requires - domain entities, permissions matrix, API contracts, state transitions, data ownership, migration plan, screen inventory, edge cases, test fixtures and acceptance tests - for product-owner validation.
---

# Feature design pack

Write to `docs/design/<product>/<feature>.md`. Read the product spec, docs/ARCHITECTURE.md, docs/SECURITY.md, docs/UI-UX.md and accepted ADRs first.

Sections (all mandatory; write "N/A — reason" if truly not applicable):
1. Scope and non-goals (quote the spec line it implements).
2. Domain entities: fields, types, required/optional, invariants, company ownership. Money = decimal + ISO currency; timestamps UTC.
3. Permissions matrix: roles × actions (deny by default), company-scope rule, audit events emitted.
4. API contract: endpoints (`/api/v1/...`), request/response schemas, error codes (RFC 9457), pagination, idempotency, which become OpenAPI.
5. State transitions (diagram or table) with who may trigger each.
6. Data ownership: which product/schema owns each table; what is read from ERP vs owned by ALIAS.
7. Migration plan: new tables/columns/indexes/constraints; upgrade from previous version; rollback.
8. Screen inventory: screens, key components, loading/empty/error/permission-denied/offline states, fr/en/ar, RTL, 1440/768/390 behaviour.
9. Edge cases and failure modes.
10. Test fixtures (synthetic only) and acceptance tests with IDs (`AT-<milestone>-NN`), each mapped to test level (unit / integration / API-authz / e2e).
11. OPEN DECISIONS: question, options, recommendation, owner. Never guess ERP field mappings or invent customer requirements.

End by asking the product owner to validate the pack. No implementation until validated.
