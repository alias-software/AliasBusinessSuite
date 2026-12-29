# ADR-0002: Repository and module structure

- Status: **Accepted** (2026-11-25, product owner — Control Room D-01)
- Date: 2026-11-25
- Amendment note, 2026-12-29 (fact only, decision unchanged): the primitives `CompanyId`, `UtcClock` and `Result` do not exist in `src/`; `Money` is planned. The `api-client` package is written by hand; generation is postponed to M2 (D-32). Adapter naming and the mock project name are amended by [ADR-0014](0014-connect-adapter-composition.md).

## Context
- Each product must be independently deployable and licensable (CLAUDE.md, COMMERCIAL.md).
- "Modular monolith per product initially; shared versioned packages, not shared mutable business tables" (ARCHITECTURE.md).
- Core and Connect are built only as needed for CRM initially. Alias AI and Alias PB stay in their own repositories.
- One human owner plus Claude agents; parallel work in worktrees.

## Options considered
1. **Single private monorepo for the suite** (Core + Connect libraries, one deployable host per product, shared web packages). Pros: one CI, atomic changes to shared contracts, easy for agents; independent deployables are still separate build outputs. Cons: needs discipline so products don't reach into each other.
2. Repo per product + package feed for Core/Connect. Pros: hard boundaries. Cons: version juggling across repos from day one; slows a one-person team; cross-repo agent work is clumsy.

## Decision
Option 1 now; extract a product into its own repo later if a commercial or team reason appears. Boundaries are enforced by project references and architecture tests, not by repo walls.

```
AliasBusinessSuite/
├─ .claude/                 agents, skills, hooks, settings (project-scoped Claude Code)
├─ docs/                    adr/, analysis/, design/, milestones/, threat-models/, runbooks/, status/
├─ products/                product specifications (existing)
├─ src/
│  ├─ core/
│  │  ├─ Alias.Core.Domain          primitives: CompanyId, Money, UtcClock, Result
│  │  ├─ Alias.Core.Identity        users, memberships, roles, permissions (ASP.NET Core Identity)
│  │  ├─ Alias.Core.Companies       tenant/company model + company context
│  │  ├─ Alias.Core.Audit           audit events (append-only)
│  │  └─ Alias.Core.AspNetCore      auth wiring, company-context middleware, problem details, OpenAPI conventions
│  ├─ connect/
│  │  ├─ Alias.Connect.Abstractions adapter contracts (read-only), sync run model
│  │  ├─ Alias.Connect.Mock         synthetic ERP adapter (M1)
│  │  └─ Alias.Connect.Runtime      sync orchestration, retries, idempotency
│  └─ crm/
│     ├─ Alias.Crm                  CRM module: domain + application + EF persistence (schema `crm`)
│     └─ Alias.Crm.Host             deployable ASP.NET Core host (API + serves SPA build)
├─ web/
│  ├─ packages/ui                   ALIAS design tokens + components (Tailwind, Radix)
│  ├─ packages/i18n                 shared fr/en/ar resources and helpers
│  ├─ packages/api-client           generated from OpenAPI
│  └─ apps/crm                      CRM SPA (Vite + React)
├─ tests/
│  ├─ Alias.Core.Tests, Alias.Crm.Tests            unit
│  ├─ Alias.Crm.IntegrationTests                   API + PostgreSQL via Testcontainers
│  ├─ Alias.Architecture.Tests                     dependency-rule tests
│  └─ e2e/                                         Playwright
├─ tools/                   synthetic data seeder (later: license signer — kept out of shipped artifacts)
├─ deploy/                  docker compose (dev/demo), Windows service scripts (later)
├─ scripts/                 ci.ps1 / ci.sh — the same gates CI runs
└─ Directory.Build.props, Directory.Packages.props, global.json, pnpm-workspace.yaml, .editorconfig
```

Dependency rules (enforced by architecture tests):
- `Alias.Crm` may reference `Alias.Core.*` and `Alias.Connect.Abstractions`; never Sage-specific adapters.
- `Alias.Core.*` references no product.
- Connect writes into CRM only through a CRM application interface (in-process call), never by touching `crm` tables.
- Future products (GED, Workflow…) get their own `src/<product>/` module and host and their own schema.

## Independent migrations, upgrades and restoration (D-01 correction)
- **[M1]** Each product deployment has **its own database**. Core and Connect are libraries whose schemas (`core`, `connect`) are created *inside each product's database* by that product's migrations; products never share a database or a migration history.
- **[M1]** Each module keeps its own EF migrations and history table (`__ef_migrations_core`, `__ef_migrations_connect`, `__ef_migrations_crm`); each product host ships one migration bundle that applies its modules in order. Module migrations reference only their own schema plus declared upstream module versions (Core before Connect before CRM).
- **[M1]** Migration test: apply to an empty database; no pending model changes.
- **[PP-04]** Before customer deployment: upgrade test from the previous released version, rollback/restore procedure, and backup/restore of **one product without touching any other product** (QUALITY.md release gate).
- A future central identity (ADR-0005) must not create a shared mutable business database; it would be its own product with its own DB.

## Consequences
- Each product host is a separate Docker image / Windows service and carries its own license entitlement check.
- Core is consumed as project references now; becomes versioned internal NuGet/npm packages when a second product ships or when a product leaves the repo.
- Central package management (`Directory.Packages.props`) keeps versions consistent.

## Verification
Architecture tests (reflection-based, no third-party library required) fail the build on forbidden references.
