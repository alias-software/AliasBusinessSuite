# ADR-0003: Technology stack and versions

- Status: **Accepted** (2026-11-25, product owner — Control Room D-01)
- Date: 2026-11-25

## Context
ARCHITECTURE.md baseline: React + TypeScript + Tailwind; ASP.NET Core supported LTS; PostgreSQL; Python only where justified; Docker for servers; Windows-compatible deployment. Exact versions to be selected from official sources and recorded.

## Decision

| Layer | Choice | Version policy |
|---|---|---|
| Backend runtime | .NET 10 (LTS) / ASP.NET Core 10 | `global.json` pinned to the exact SDK 10.0.405 (runtime 10.0.16; was 10.0.404 until 2026-12-29, 10.0.401 until 2026-11-29, D-20) with `rollForward: disable` (2026-11-28: GitHub runners ship newer patches, which `latestPatch` silently picked up; patch updates are now deliberate pin bumps, checked monthly per DEV-SETUP) |
| ORM / DB driver | EF Core 10 + Npgsql EF provider | same major as runtime |
| Database | PostgreSQL 18 (dev, CI) ; support matrix for customers 17–18 to be confirmed | Testcontainers image pinned by tag |
| Auth | ASP.NET Core Identity + cookie auth (ADR-0005) | framework |
| API | Minimal APIs + built-in OpenAPI document generation; RFC 9457 problem details | framework |
| Validation | Built-in .NET validation for request DTOs + domain invariants in code; zod on the client | framework / zod |
| Logging/telemetry | Microsoft.Extensions.Logging + OpenTelemetry (OTLP) ; structured JSON logs with redaction | Apache-2.0 |
| Frontend | React + TypeScript (strict) + Vite + Tailwind CSS v4 | exact versions pinned in lockfile at scaffold |
| Frontend libs | TanStack Query, React Router, react-i18next, react-hook-form + zod, Radix primitives (shadcn/ui pattern), lucide icons, openapi-typescript/openapi-fetch | MIT/ISC — see DEPENDENCIES.md |
| Package manager | pnpm workspaces; Node 24 LTS | `packageManager` field + `engines` |
| Tests | xUnit v3, Testcontainers for .NET, WebApplicationFactory, Vitest + Testing Library, Playwright + @axe-core/playwright | |
| Background work | M1: in-process, persisted sync-run record. M2: ADR for durable job runner (own PostgreSQL-backed queue vs Quartz.NET vs Hangfire — license review required) | |

Rejected / avoided for licensing reasons (re-verify at selection time): MediatR ≥13, AutoMapper ≥15, FluentAssertions ≥8, MassTransit ≥9, Duende IdentityServer (all commercial licences now), plus AGPL/non-commercial libraries.

**Amendment 2026-12-29 (lead decision, M2 F2), API types:** the TypeScript types are generated from `openapi/<product>.v1.json` by a small generator of our own (`web/packages/api-client/scripts/openapi-types.mjs`), not by openapi-typescript. Reason: openapi-typescript 7.13.0 declares the peer `typescript: ^5.x` and we use 6.0.3. The generator refuses every part of OpenAPI it does not know, and a test fails when the committed types are out of date. Revisit when upstream supports TypeScript 6.

## Consequences
- One language per tier; agents and reviewers share conventions.
- Built-in framework features are preferred over third-party packages to keep the license surface small.
- Exact package versions are recorded in DEPENDENCIES.md when the scaffold is created (from the lockfiles), not guessed now.

## Verification
CI checks: SDK version via `global.json`, `pnpm install --frozen-lockfile`, NuGet lock files (`RestorePackagesWithLockFile`), license allow-list check.

## Open questions
- Customer PostgreSQL support matrix for on-prem (17 and 18?).
- Do any on-prem customers require SQL Server instead of PostgreSQL? (Assumed **no**; would be a major change.)
