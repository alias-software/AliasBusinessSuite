# Dependency and license inventory

Status 2026-11-25: application packages are a **proposal** (nothing installed in the repo yet); development tools in §1 and §6 are installed and verified. Licenses below are from current knowledge and must be re-verified against each project's official LICENSE at the moment it is added (the adding agent records the exact version + verified license here). No paid dependency is added without product-owner approval.

## 1. Development tools (machine)

| Tool | Version found | License | Shipped to customers? | Notes |
|---|---|---|---|---|
| .NET SDK | 10.0.401 | MIT | runtime only | |
| Node.js | 24.14.0 | MIT | no | |
| pnpm | 12.8.1 | MIT | no | |
| PostgreSQL | 18 | PostgreSQL License (permissive) | yes (on-prem installs) | |
| Git | 2.55.0 | GPL-2.0 | no | tool only |
| Docker Desktop (WSL 2 backend) | 29.9.3, Compose v5.7.1 | Docker Subscription Service Agreement — **Docker Desktop Personal (free)**: owner confirmed ALIAS is under 250 employees and USD 10 M revenue (D-13, closed 2026-11-25) | no | no subscription without owner approval |
| typescript-language-server / typescript | 6.0.3 / 6.0.3 (global npm) | Apache-2.0 | no | Claude Code LSP |
| csharp-ls | 0.28.0 (global dotnet tool) | MIT | no | Claude Code LSP |
| GitHub CLI (gh) | 2.103.3 (winget, user scope) | MIT | no | D-08 |
| Claude Code | 2.1.158 | Anthropic commercial terms | no | |

## 2. Proposed backend packages (NuGet)

| Package | Purpose | License (to verify) |
|---|---|---|
| Microsoft.AspNetCore.* / Microsoft.AspNetCore.Identity.EntityFrameworkCore | host, auth, identity | MIT |
| Microsoft.AspNetCore.OpenApi | OpenAPI document | MIT |
| Microsoft.EntityFrameworkCore (+ Design) | ORM, migrations | MIT |
| Microsoft.AspNetCore.DataProtection.EntityFrameworkCore | persist Data Protection key ring in the product DB (ADR-0005) | MIT |
| Npgsql.EntityFrameworkCore.PostgreSQL | PostgreSQL provider | PostgreSQL License |
| OpenTelemetry.* | traces/metrics/logs | Apache-2.0 |
| xunit.v3 | tests | Apache-2.0 |
| Microsoft.AspNetCore.Mvc.Testing | API tests | MIT |
| Testcontainers.PostgreSql | disposable PostgreSQL | MIT |
| Scalar.AspNetCore (dev only, optional) | API explorer UI | MIT |

## 3. Proposed frontend packages (npm)

| Package | Purpose | License (to verify) |
|---|---|---|
| react, react-dom | UI | MIT |
| typescript | language | Apache-2.0 |
| vite, @vitejs/plugin-react | build | MIT |
| tailwindcss v4 | styling | MIT |
| @radix-ui/* (shadcn/ui pattern, code copied in-repo) | accessible primitives | MIT |
| @tanstack/react-query, @tanstack/react-table | data fetching, grids | MIT |
| react-router | routing | MIT |
| i18next, react-i18next | i18n | MIT |
| react-hook-form, zod, @hookform/resolvers | forms/validation | MIT |
| lucide-react | icons | ISC |
| clsx, tailwind-merge, class-variance-authority | class utilities | MIT |
| openapi-typescript, openapi-fetch | typed API client | MIT |
| vitest, @testing-library/react, jsdom | unit tests | MIT |
| @playwright/test | e2e | Apache-2.0 |
| @axe-core/playwright | accessibility checks | MPL-2.0 (dev only, not shipped — acceptable) |
| eslint, typescript-eslint, prettier | lint/format | MIT |
| Fonts: Inter, IBM Plex Sans Arabic or Noto Sans Arabic (self-hosted) | typography | SIL OFL-1.1 |

## 4. Security / CI tooling (proposed to run as pinned Docker images — no global install)

| Tool | Purpose | License (to verify) | Notes |
|---|---|---|---|
| gitleaks | secret scan | MIT | |
| Semgrep Community Edition | SAST | engine LGPL-2.1; registry rules under the Semgrep Rules License (internal use OK, not for competing products) | |
| Trivy | dependency/container/IaC scan | Apache-2.0 | |
| OWASP ZAP | DAST (authorized staging only) | Apache-2.0 | later milestone |
| `dotnet list package --vulnerable`, `pnpm audit` | dependency vulnerabilities | built-in | |
| License checker for NuGet/npm | license allow-list gate | to select (M1 day 1) | |
| SBOM (CycloneDX) | transitive dependency inventory for D-12 | Trivy `--format cyclonedx` (Apache-2.0) | no extra tool; generated per build |

## 5. Avoid list (commercial or restrictive licenses — re-verify before any exception)

| Library | Reason |
|---|---|
| MediatR ≥ 13, AutoMapper ≥ 15 | moved to commercial licensing |
| FluentAssertions ≥ 8 | commercial license (Xceed) |
| MassTransit ≥ 9 | commercial license |
| Duende IdentityServer | commercial license — use ASP.NET Core Identity now, OpenIddict (Apache-2.0) later |
| Hangfire Pro (core is LGPL) | evaluate in M2 job-runner ADR |
| QuestPDF | community license limited by revenue — relevant for CRM quote PDFs; evaluate alternatives in CRM quote design |
| iText (AGPL), EPPlus ≥ 5 (Polyform Noncommercial), ImageSharp (Six Labors split license) | copyleft / non-commercial / revenue thresholds |
| AG Grid Enterprise, Highcharts, other paid UI kits | paid — use TanStack Table; charting library chosen in BI ADR |

## 6. Claude Code tooling (see docs/CLAUDE-TOOLING.md)

| Item | Scope | Source | License/terms | Status |
|---|---|---|---|---|
| superpowers 7.0.0 | user | github.com/obra/superpowers | MIT (to verify) | installed before this project |
| ui-ux-pro-max 2.15.0 | user | github.com/nextlevelbuilder/ui-ux-pro-max-skill | to verify | installed before this project |
| security-guidance 2.0.21, frontend-design 1.1.1, typescript-lsp 1.0.0, csharp-lsp 1.0.0 | project | anthropics/claude-plugins-official | Apache-2.0 | installed 2026-11-25 (D-03) |
| context7 (hosted MCP) | project | Anthropic marketplace entry → Upstash hosted service | service terms (no code shipped) | installed; sign-in pending; guarded |
| @playwright/mcp 0.0.85 | project `.mcp.json` (pinned) | npm, microsoft/playwright-mcp | Apache-2.0 | configured 2026-11-25; project approval pending |
