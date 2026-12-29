# Dependency and license inventory

Status 2026-11-27 (M1 T01 scaffold), updated 2026-11-29 (M1 T07a web foundation, §7.7, and T07a review round 1): packages **actually in the repository** are listed in §7 (exact versions from `Directory.Packages.props` / NuGet lock files, the pnpm `catalog:` / `pnpm-lock.yaml`, `scripts/tool-images.env` and `.github/workflows/ci.yml`). §2–§3 remain the proposal for later tasks. Licenses in §7 were checked at adoption against the registry metadata (NuGet `licenseExpression`, npm `license`, GitHub repository licence) and the Trivy licence scan. Publication cut-offs (at least two weeks before adoption): T01 packages on or before 2026-11-13, T07a packages (§7.7) on or before 2026-11-14. No paid dependency is added without product-owner approval.

## 1. Development tools (machine)

| Tool | Version found | License | Shipped to customers? | Notes |
|---|---|---|---|---|
| .NET SDK | 10.0.405 (runtime 10.0.16; released 2026-12-08; pinned in `global.json` since 2026-12-29, before that 10.0.404, D-20) | MIT | runtime only | Old SDKs 10.0.400/10.0.401 and runtimes 10.0.11/10.0.12 removed 2026-11-30 (D-22, winget); 10.0.404 / 10.0.15 is still installed on the PC next to it |
| Node.js | 24.14.0 | MIT | no | |
| pnpm | 12.8.1 (published 2026-09-28; pinned in `packageManager`) | MIT | no | |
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
| openapi-typescript, openapi-fetch | typed API client. **Not used** (2026-12-29, lead decision, M2 F2): openapi-typescript 7.13.0 declares the peer `typescript: ^5.x` and we use 6.0.3. The types come from our own generator, `web/packages/api-client/scripts/openapi-types.mjs`, without a new package. Revisit when upstream supports TypeScript 6 | MIT |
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
| License checker for NuGet/npm | license allow-list gate | Trivy `--scanners license` with `trivy.yaml` (selected M1 day 1; no extra tool) | |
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

## 7. In the repository (M1 T01, 2026-11-27)

None of the packages below ships to customers yet: the CRM host currently uses only the ASP.NET Core shared framework (MIT). All entries are build, test or CI tooling.

### 7.1 NuGet (`Directory.Packages.props`, central package management; lock files committed)

| Package | Version | Published | License | Purpose |
|---|---|---|---|---|
| xunit.v3 | 4.0.3 | 2026-11-09 | Apache-2.0 | test framework (Microsoft Testing Platform v2 runner; `global.json` `test.runner`) |
| Microsoft.AspNetCore.Mvc.Testing | 10.0.16 | 2026-12-08 | MIT | `WebApplicationFactory` host tests; aligned with runtime 10.0.16 (Dependabot PR #4, 2026-11-29) |

Transitive (from the lock files, 46 packages, test projects only): `xunit.v3.*` 4.0.3 and `xunit.analyzers` 2.3.0 (Apache-2.0); `Microsoft.Testing.Platform*` / `Microsoft.Testing.Extensions.*` 2.5.2 (MIT); `Microsoft.Extensions.*`, `Microsoft.AspNetCore.TestHost`, `System.Diagnostics.EventLog` 10.0.12 (MIT); `Microsoft.ApplicationInsights` 2.23.0 (MIT, pulled by the testing-platform telemetry extension — telemetry is disabled with `TESTINGPLATFORM_TELEMETRY_OPTOUT=1` in the CI scripts); `Microsoft.Bcl.AsyncInterfaces` 6.0.0, `Microsoft.Win32.Registry` 5.0.0, `System.Security.AccessControl` 6.0.1 (MIT). Trivy licence scan: 48/48 licences resolved, all MIT or Apache-2.0. No package from the avoid list (§5).

### 7.2 npm (`pnpm-workspace.yaml` `catalog:`; `pnpm-lock.yaml` lockfile v9.0; `minimumReleaseAge: 20160` = 14 days)

| Package | Version | Published | License | Purpose |
|---|---|---|---|---|
| react, react-dom | 19.3.1 | 2026-10-14 | MIT | UI runtime |
| @types/react, @types/react-dom | 19.3.0 | 2026-09-09 | MIT | types |
| typescript | 6.0.3 | 2026-04-16 | Apache-2.0 | language (7.x not used: typescript-eslint 8.74 supports `<6.1.0`) |
| vite | 8.3.8 | 2026-11-11 | MIT | build / dev server |
| @vitejs/plugin-react | 6.3.0 | 2026-11-09 | MIT | React transform for Vite |
| vitest | 5.1.0 | 2026-11-02 | MIT | unit tests |
| eslint | 10.16.0 | 2026-11-27 | MIT | lint (10.14.0 → 10.16.0 on 2026-12-22 to reach minimatch 11.x, closing EX-03; 10.17.0 not used: published 2026-12-11 19:40 UTC, inside the 14-day `minimumReleaseAge` window) |
| @eslint/js | 10.0.1 | 2026-02-06 | MIT | ESLint recommended rules |
| typescript-eslint | 8.74.0 | 2026-11-23 | MIT | TypeScript lint (strict + stylistic, type-checked); 8.72.2 → 8.74.0 on 2026-12-22 (`@typescript-eslint/typescript-estree` 8.74.0 requires minimatch `^11.0.1`); 8.75.0 (2026-12-07 17:06 UTC) not needed for the fix, 8.76.0+ inside the 14-day window |
| eslint-plugin-react-hooks | 7.1.1 | 2026-04-17 | MIT | hooks rules |
| eslint-plugin-react-refresh | 0.5.7 | 2026-09-14 | MIT | Vite fast-refresh safety |
| globals | 17.14.0 | 2026-11-01 | MIT | ESLint globals |
| prettier | 3.10.1 | 2026-11-12 | MIT | formatting |

Transitive: 207 packages in the lockfile (all dev tooling). Trivy licence scan of the 175 installed on Windows: MIT 137, Apache-2.0 16, ISC 10, BSD-2-Clause 6, BSD-3-Clause 2, **MPL-2.0 2** (`lightningcss` 1.33.0 + its platform binary, via vite — dev-only, allowed by docs/REVIEW-GATES.md §1), CC-BY-4.0 1 (`caniuse-lite` data), BlueOak-1.0.0 1 (`minimatch` 10.2.6, permissive). The other 32 lockfile entries are optional platform binaries / WASM fallbacks not installed on this OS (`@rolldown/binding-*`, `lightningcss-*`, `@emnapi/*`, `@napi-rs/wasm-runtime`, `@tybys/wasm-util`, `tslib`, `fsevents`), so Trivy has no licence data for them locally; on Linux CI the Linux binaries are installed and scanned instead. Full list with licences: `artifacts/sbom.cdx.json` (generated by the CI scripts). *(Snapshot of 2026-11-27; since 2026-12-22 minimatch is 11.0.11 and its new dependency `@isaacs/nonrecursive-glob-match` 1.1.0 (published 2026-11-05, BlueOak-1.0.0, dev only) is in the lockfile.)*

### 7.3 Security / CI tools (Docker images, `scripts/tool-images.env`, tag + digest)

| Tool | Image | Published | License | Notes |
|---|---|---|---|---|
| gitleaks | `zricethezav/gitleaks:v8.30.1@sha256:c00b6bd0…abbb7f` | 2026-03-21 | MIT | history (`--all`) + working tree |
| Semgrep CE | `semgrep/semgrep:1.185.0@sha256:67518c17…95a0d` | 2026-11-10 | engine LGPL-2.1; registry rules (`p/csharp`, `p/typescript`, `p/react`, `p/secrets`) under the Semgrep Rules License v1.0 (internal use; not for a competing product) | `--metrics=off`; `--strict`; registry packs are fetched at run time and are **not version-pinned** (approved standing exception EX-02: rule inventory + hashes in `artifacts/semgrep-rules.json`, baseline `.semgrep/registry-baseline.txt`); ALIAS rules run separately with `--disable-nosem` |
| Trivy | `aquasec/trivy:0.76.2@sha256:8f6bb947…9768fb` | 2026-11-05 | Apache-2.0 | vuln (HIGH/CRITICAL fail unless the exact id + purl pair is declared by an approved, unexpired exception whose §5 expiry matches, and the package is a development dependency in the report — `scripts/check-exceptions.mjs --trivy-gate`; no pair accepted since EX-04 was closed on 2026-12-18; no Trivy ignore file), licence policy `trivy.yaml`, CycloneDX SBOM; `--disable-telemetry`; vulnerability DB downloaded at run time |

### 7.4 GitHub Actions (`.github/workflows/ci.yml`, pinned by full commit SHA)

| Action | Version | Commit SHA | Published | License |
|---|---|---|---|---|
| actions/checkout | v7.0.1 | 3d3c42e5aac5ba805825da76410c181273ba90b1 | 2026-07-20 | MIT |
| actions/setup-dotnet | v6.1.0 | 0f4a354dd5547a28c70b7853dbd95d5b67886e73 | 2026-11-03 | MIT |
| pnpm/action-setup | v6.1.1 (annotated tag → commit) | 73e46992e05b19abd31f2f3c20e0e7370d762115 | 2026-11-03 | MIT |
| actions/setup-node | v7.1.0 | 949feb2413d6458794dcd2491c4babbbce0c15c1 | 2026-10-08 | MIT |
| actions/upload-artifact | v7.0.2 | cf430e030ddbb5b0abf93d22962f4752f3646cd9 | 2026-10-07 | MIT |
| actions/cache | v6.1.0 (lightweight tag → commit) | 55cc8345863c7cc4c66a329aec7e433d2d1c52a9 | 2026-06-26 | MIT — caches the Trivy vulnerability DB (daily key) |

Runner image: `ubuntu-24.04` (GitHub-hosted, included in GitHub Free minutes).

### 7.5 Known vulnerabilities (approved exceptions, below-threshold and resolved findings)

| Package | Version | Finding | Severity | Fix | Status |
|---|---|---|---|---|---|
| minimatch (via eslint, dev only) | 10.2.6 → **11.0.11** | CVE-2026-118764 — DoS via crafted glob pattern expansion | MEDIUM | 11.0.1 (major; eslint 10.14 required `^10.2.6`); adopted **11.0.11** (published 2026-12-07T18:05:48Z) | **Resolved 2026-12-22** (branch `ci/minimatch-eslint`): catalog bump eslint 10.14.0 → **10.16.0** (published 2026-11-27, requires `minimatch ^11.0.5`, `@eslint/config-array` 0.23.7 also `^11.0.5`) and typescript-eslint 8.72.2 → **8.74.0** (published 2026-11-23, `@typescript-eslint/typescript-estree` requires `^11.0.1`); `pnpm install` resolved minimatch 11.0.11 — the highest `^11` version past the 14-day `minimumReleaseAge` at install time (11.0.12, published 2026-12-08T18:07Z, was still inside the window); integrity `sha512-GGZfWn3z…Cws6bQ==` matches the registry. No `pnpm.overrides`, `minimumReleaseAge` unchanged, TypeScript stays 6.0.3, jsdom stays 29.1.1; `pnpm why minimatch -r` → only 11.0.11 (eslint / typescript-eslint dev chains), `--prod` → none. New transitive dependency `@isaacs/nonrecursive-glob-match` 1.1.0 (2026-11-05, BlueOak-1.0.0). EX-03 (approved 2026-11-27, D-17; expiry 2026-12-31) removed from docs/exceptions.json and docs/REVIEW-GATES.md §5 before its expiry |
| minimatch (via eslint, dev only) | 10.2.6 → **11.0.11** | CVE-2026-140006 — `minimatch.escape()` / `braceExpand()` can produce patterns that do not match only the literal input (published 2026-11-30) | MEDIUM | 11.0.8 (major); adopted **11.0.11** | **Resolved 2026-12-22** by the same upgrade (row above). Before that it was below the HIGH/CRITICAL gate threshold and visible in the full Trivy table, never suppressed |
| cross-spawn (via eslint 10.14.0, dev only) | 7.0.6 → **7.1.2** | CVE-2026-137199 — command injection on Windows when spawning batch files; CVE-2026-137198 — argument injection on Windows via backslashes before a double quote; CVE-2026-137197 — command injection on Windows when the command is not a plain program name or path (all published 2026-11-30) | **CRITICAL** (137199), **HIGH** (137198, 137197) | 7.1.0 fixes 137199 and 137198, 7.1.1 fixes 137197; adopted **7.1.2** (published 2026-11-29T03:57:00Z, past the 14-day `minimumReleaseAge` since 2026-12-13T03:57:00Z) | **Resolved 2026-12-18** (branch `ci/cross-spawn-7.1.2`): lockfile-only update by normal resolution within eslint 10.14.0's `^7.0.6` (`pnpm update cross-spawn`; integrity `sha512-8BPK2r+s…DEOgPg==` matches the registry); no `pnpm.overrides`, no other package changed, `minimumReleaseAge` unchanged; `pnpm why cross-spawn -r` → only 7.1.2, `--prod` → none. EX-04 (approved 2026-12-02, D-27, amended 2026-12-05 and D-29; expired 2026-12-14) removed from docs/exceptions.json and docs/REVIEW-GATES.md §5; the Trivy gate passes with 0 accepted findings. EX-04 expired before the upgrade PR, so the gate failed on every branch from 2026-12-15 until this change |

### 7.6 T02 — database schema, migrations, roles, seeder (2026-11-28, branch `m1/02-schema`)

Added by the `database` agent. Versions published on or before 2026-11-14; licences from the NuGet `licenseExpression` (verified again by the Trivy licence gate). No package from the avoid list (§5); no paid dependency.

| Package / tool | Version | Published | License | Used by | Purpose |
|---|---|---|---|---|---|
| Microsoft.EntityFrameworkCore.Relational (+ EF Core, Abstractions, Analyzers transitive) | 10.0.16 | 2026-12-08 | MIT | Core.Companies/Identity/Audit/AspNetCore, Connect.Runtime, Crm | ORM, migrations |
| Npgsql.EntityFrameworkCore.PostgreSQL (+ Npgsql 10.0.3) | 10.0.3 | 2026-07-10 (Npgsql 2026-05-27) | PostgreSQL | Core.AspNetCore, Connect.Runtime, Crm | PostgreSQL provider |
| EFCore.NamingConventions | 10.0.1 | 2026-01-22 | Apache-2.0 | same | snake_case tables/columns/constraints |
| Microsoft.AspNetCore.Identity.EntityFrameworkCore (+ Microsoft.Extensions.Identity.Core/Stores) | 10.0.16 | 2026-12-08 | MIT | Core.AspNetCore | Identity user tables (ADR-0005) |
| Microsoft.AspNetCore.DataProtection.EntityFrameworkCore (+ DataProtection, Cryptography.*) | 10.0.16 | 2026-12-08 | MIT | Core.AspNetCore | `core.data_protection_keys` (ADR-0005) |
| Microsoft.EntityFrameworkCore.Design (PrivateAssets=all) | 10.0.16 | 2026-12-08 | MIT | tools/Alias.Seed only (design-time startup project; not in the host) | `dotnet ef migrations add` |
| dotnet-ef (local tool, `dotnet-tools.json`) | 10.0.16 | 2026-12-08 | MIT | developers | migration scaffolding |
| Testcontainers.PostgreSql (+ Testcontainers 4.16.0) | 4.16.0 | 2026-10-08 | MIT | tests/Alias.Crm.IntegrationTests | disposable PostgreSQL |
| Docker image `postgres:18.6-alpine3.24@sha256:9ba53c7d41ea093baf5c1ba635ba5434c4f979880527d49bb7d9237d3193085b` | 18.6 | 2026-11-05 (image build) | PostgreSQL License (image: various OSS) | tests only (pinned in `PostgresFixture.Image`) | real PostgreSQL 18 |

**Why 10.0.15 and not 10.0.12 (the installed runtime):** `Microsoft.AspNetCore.DataProtection` 10.0.12 pulls `System.Security.Cryptography.Xml` and `System.Security.Cryptography.Pkcs` 10.0.12, which carry HIGH advisories (GHSA-r955-8q5j-3h83, GHSA-7hqp-7c5m-4vq6, GHSA-c399-9853-6jmj, GHSA-846f-f764-76mx) fixed in 10.0.13+; NuGet audit failed the restore. `Microsoft.AspNetCore.Mvc.Testing` stays at 10.0.12 (T01). **Correction (T02 review S-02):** the 10.0.15 packages do **not** protect the CRM host. The host is framework-dependent and runs on the shared `Microsoft.AspNetCore.App` 10.0.12 runtime, whose own `System.Security.Cryptography.Xml` / Data Protection assemblies are used at run time; the package pins only fix the NuGet audit of the package graph (and test/tool projects). **Runtime update (SDK/runtime 10.0.13+) required before Data Protection is configured in T03 — owner decision D-20.** `global.json` is outside T02.

**S-02 resolved for this PC and CI (D-20, 2026-11-29):** SDK 10.0.404 with shared runtimes `Microsoft.NETCore.App` / `Microsoft.AspNetCore.App` / `Microsoft.WindowsDesktop.App` 10.0.15 (released 2026-11-10, more than two weeks before adoption) installed on the development PC via `winget install Microsoft.DotNet.SDK.10 --version 10.0.404` (installer hash verified). `global.json` and the `actions/setup-dotnet` step pin SDK 10.0.404 exactly (`rollForward: disable`; action unchanged, v6.1.0 by SHA). The "toolchain versions" gate of `scripts/ci.sh` and `scripts/ci.ps1` now also fails when the highest installed 10.0.x `Microsoft.NETCore.App` or `Microsoft.AspNetCore.App` runtime — the one framework-dependent build/test hosts roll forward to — is below 10.0.15. Older runtimes 10.0.11/10.0.12 remain installed on the PC until D-22 but are not selected while 10.0.15 is present. Not covered by this check: demo, customer and Windows on-prem hosts — their runtime minimum (>= 10.0.15) still has to be enforced by the deployment runbook / installer before T03 Data Protection is used there. Package alignment: `Microsoft.AspNetCore.Mvc.Testing` is still 10.0.12 (tests/Alias.Crm.IntegrationTests only). It pulls `Microsoft.AspNetCore.TestHost` 10.0.12 and several `Microsoft.Extensions.*` 10.0.12 packages transitively; the `Microsoft.Extensions.*` assemblies are part of the 10.0.15 shared framework, which wins conflict resolution, while TestHost 10.0.12 is used as is (no advisory at the time of writing; NuGet audit passes). Mvc.Testing 10.0.15 is published on NuGet — align it in a separate dependency change.

Transitive packages new in the lock files (all MIT unless noted): Testcontainers chain — `Docker.DotNet.Enhanced*` 4.3.3, `BouncyCastle.Cryptography` 2.7.0, `SSH.NET` 2026.0.0, `SharpZipLib` 1.4.2, `Newtonsoft.Json` 13.0.4 (tests only); EF Design chain (seeder/design time only) — `Microsoft.CodeAnalysis.*` 5.0.0 / Analyzers 3.11.0, `Microsoft.Build.Framework` 18.0.2, `Microsoft.VisualStudio.SolutionPersistence` 1.0.52, `Mono.TextTemplating` 3.0.0, `System.CodeDom` 6.0.0, `System.Composition*` 9.0.0, `Humanizer.Core` 2.14.1; runtime chain — `Microsoft.Extensions.*` 10.0.15, `System.Security.Cryptography.Xml/Pkcs` 10.0.15.

### 7.7 T07a — web foundation (npm, fonts, icons; 2026-11-29)

Added in branch `m1/07a-web-foundation` (pnpm `catalog:`, exact versions, `minimumReleaseAge` 14 days respected: `pnpm install` reports "Lockfile passes supply-chain policies"). Every version was published on or before 2026-11-14 (npm registry `time` field, checked 2026-11-29). All packages are on the §3 proposal list (or are the required peer/plugin of one) — no paid dependency, no avoid-list (§5) package.

| Package | Version | Published | License | Ships to customers? | Purpose / §3 entry |
|---|---|---|---|---|---|
| tailwindcss | 4.3.5 | 2026-11-06 | MIT | build only (CSS output) | styling (§3 "tailwindcss v4") |
| @tailwindcss/vite | 4.3.5 | 2026-11-06 | MIT | build only | Tailwind v4 Vite plugin (same project as tailwindcss) |
| @radix-ui/react-dialog | 1.3.1 | 2026-10-12 | MIT | yes | Dialog, Drawer (§3 "@radix-ui/*") |
| @radix-ui/react-dropdown-menu | 2.2.1 | 2026-10-12 | MIT | yes | LanguageSwitcher, CompanySwitcher menus |
| @radix-ui/react-checkbox | 1.4.1 | 2026-10-12 | MIT | yes | Checkbox |
| @radix-ui/react-toast | 1.3.1 | 2026-10-12 | MIT | yes | Toast |
| @radix-ui/react-slot | 1.5.0 | 2026-10-12 | MIT | yes | Button `asChild` |
| @tanstack/react-table | 9.3.1 | 2026-10-12 | MIT | yes | DataTable (§3) |
| i18next | 27.1.1 | 2026-11-10 | MIT | yes | i18n (§3, ADR-0009) |
| react-i18next | 18.0.1 | 2026-11-08 | MIT | yes | i18n React bindings (§3, ADR-0009) |
| lucide-react | 1.73.0 | 2026-11-14 | ISC | yes | icons (§3, ADR-0009) |
| clsx | 2.1.1 | 2024-04-23 | MIT | yes | class utilities (§3) |
| tailwind-merge | 3.7.0 | 2026-09-12 | MIT | yes | class utilities (§3) |
| @testing-library/react | 16.3.3 | 2026-08-27 | MIT | no (dev) | component tests (§3) |
| @testing-library/dom | 10.4.2 | 2026-09-13 | MIT | no (dev) | required peer of @testing-library/react |
| @testing-library/user-event | 14.6.10 | 2026-11-12 | MIT | no (dev) | keyboard/pointer simulation in tests (Testing Library, brief §7) |
| jsdom | 29.1.1 | 2026-04-30 | MIT | no (dev) | DOM for Vitest (§3) |
| axe-core | 4.14.0 | 2026-10-05 | **MPL-2.0** | no (dev) | accessibility assertions in unit tests (brief §7 "vitest-axe or @axe-core/react"; axe-core used directly, no wrapper). Reciprocal licence, dev-only, unmodified — allowed by docs/REVIEW-GATES.md §1 |

Considered and **not kept**: `@radix-ui/react-select` 2.4.1 (was in the uncommitted WIP; removed — a styled native `<select>` gives full keyboard support, native mobile pickers and RTL without the dependency). `class-variance-authority` (§3) not added — variant maps are plain objects. `vitest-axe` / `@axe-core/react` not added (axe-core is called directly). `@types/node` not added (a 3-line `node:fs` declaration in `web/packages/ui/src/test/node-fs.d.ts` covers the one test that reads CSS).

Transitive: the lockfile grows from 207 to 331 package entries (+124, 0 removed). Runtime (bundled into the CRM app) transitive packages are MIT: Radix internals (`@radix-ui/primitive`, `react-primitive`, `react-presence`, `react-portal`, `react-focus-scope`, `react-dismissable-layer`, `react-menu`, `react-popper`, `react-roving-focus`, `react-collection`, `react-direction`, `react-id`, `react-context`, `react-compose-refs`, `react-use-*`, `react-visually-hidden`, `react-arrow`, `rect`), `@floating-ui/*`, `aria-hidden`, `react-remove-scroll` (+ `react-remove-scroll-bar`, `react-style-singleton`, `use-callback-ref`, `use-sidecar`, `get-nonce`, `detect-node-es`), `@tanstack/table-core`, `@tanstack/react-store`, `@tanstack/store`, `use-sync-external-store`, `html-parse-stringify`, `@babel/runtime`. Dev/build-only transitive: `@tailwindcss/node`, `@tailwindcss/oxide` (+ platform binaries, MIT; no install script — `strictDepBuilds` unchanged), `enhanced-resolve`, `tapable`, `jiti`, `graceful-fs`; jsdom stack (`undici`, `parse5`, `entities` BSD-2-Clause, `tough-cookie` BSD-3-Clause, `tldts`, `whatwg-url`, `css-tree`, `mdn-data` CC0-1.0, `@csstools/*`, `@asamuzakjp/*`, `decimal.js`, …); Testing Library stack (`aria-query` Apache-2.0, `dom-accessibility-api`, `lz-string`, `pretty-format`, `react-is`, `ansi-*`). The Trivy licence gate checks every installed package against `trivy.yaml`: on 2026-11-29 it reports **2 UNKNOWN** — `@csstools/color-helpers` 6.1.2 and `@csstools/css-syntax-patches-for-csstree` 1.1.16 are **MIT-0** (MIT No Attribution, OSI-approved; dev-only, via jsdom → `@asamuzakjp/css-color`), which is not on the allow-list. **Approved by the owner (D-23, 2026-11-29):** MIT-0 added to `unencumbered` in `trivy.yaml` and to the REVIEW-GATES §1 allow-list; both packages approved as transitive test-only dependencies (licence verified on the installed versions: package.json `license: MIT-0` and LICENSE header "MIT No Attribution (MIT-0)"). Standing approval for MIT-0 test-only dependencies, subject to normal dependency review. Details: docs/milestones/M1-tasks/T07a-handover.md §5–§6.

#### Fonts (self-hosted, `web/packages/ui/fonts/`; no font CDN)

| Font | Version / source | Files | License | Verification |
|---|---|---|---|---|
| Inter | 4.1 (rsms/inter release v4.1; same files as npm `inter-ui` 4.1.1, published 2025-06-22) | `inter/InterVariable.woff2` (variable, wght 100–900) | SIL OFL-1.1 — `inter/LICENSE.txt` (identical to `LICENSE.txt` at tag v4.1) | byte-identical to `package/variable/InterVariable.woff2` in `inter-ui-4.1.1.tgz` |
| IBM Plex Sans Arabic | 1.1.0 (npm `@ibm/plex-sans-arabic`, published 2024-11-11) | `ibm-plex-sans-arabic/IBMPlexSansArabic-{Regular,Medium,SemiBold,Bold}.woff2` | SIL OFL-1.1 with Reserved Font Name "Plex" — `ibm-plex-sans-arabic/LICENSE.txt` (identical to the package `LICENSE.txt`) | byte-identical to `package/fonts/complete/woff2/*` in `plex-sans-arabic-1.1.0.tgz`. Unmodified files: the Reserved Font Name clause (renaming required only for modified versions) does not apply; do not subset or convert without renaming |

Upstream references (npm registry `dist`, checked 2026-11-29):

| Package | Tarball | Integrity |
|---|---|---|
| `inter-ui@4.1.1` | `https://registry.npmjs.org/inter-ui/-/inter-ui-4.1.1.tgz` | `sha512-451h0J29HyOmA+JXgSi/6M12tL7ZCZ8arYKZUXiOXTJpJbAKqJvFh3k5SiV3x7tKe0C0KyrKUUiQIvvZ2PQDcA==` |
| `@ibm/plex-sans-arabic@1.1.0` | `https://registry.npmjs.org/@ibm/plex-sans-arabic/-/plex-sans-arabic-1.1.0.tgz` | `sha512-u8wIS6szLAOFvlBjCFZmtpKIqbhuIuniG2N0J+sio8vV6INH58hP0t0QNYrSl9SZtCv2Fwb4oQGuZJY3kJ4+QA==` |

Full SHA-256 of the shipped files (also in `web/packages/ui/fonts/SHA256SUMS`, verified by `web/packages/ui/src/styles/fonts.test.ts` on every `pnpm test`):

| File | SHA-256 | Upstream path in the tarball |
|---|---|---|
| `inter/InterVariable.woff2` | `693b77d4f32ee9b8bfc995589b5fad5e99adf2832738661f5402f9978429a8e3` | `package/variable/InterVariable.woff2` |
| `ibm-plex-sans-arabic/IBMPlexSansArabic-Regular.woff2` | `74112e1b7bf2e2c547989a4e947a60cba6cd1f9156e0065670134636e717199d` | `package/fonts/complete/woff2/IBMPlexSansArabic-Regular.woff2` |
| `ibm-plex-sans-arabic/IBMPlexSansArabic-Medium.woff2` | `c72f6986f50ded745d06e71e508096209c52a55a6b3a81029954e33c52ba1dd2` | `package/fonts/complete/woff2/IBMPlexSansArabic-Medium.woff2` |
| `ibm-plex-sans-arabic/IBMPlexSansArabic-SemiBold.woff2` | `869b2acd0a9660607a2025f0fe1c640110bf23d33417509328f07722922b8063` | `package/fonts/complete/woff2/IBMPlexSansArabic-SemiBold.woff2` |
| `ibm-plex-sans-arabic/IBMPlexSansArabic-Bold.woff2` | `db6650a05969c144ab5ab9bb6c3beca6ca4dbb3537bb5f2311c878dd293875b4` | `package/fonts/complete/woff2/IBMPlexSansArabic-Bold.woff2` |

OFL-1.1 allows bundling and redistribution with commercial software; the fonts may not be sold by themselves and the licence file must ship with them (it does, inside the package).

#### Icons

`lucide-react` 1.73.0 (ISC; see table above). Icons are imported per name (tree-shaken).

Médina restyle (D-26, 2026-12-05): **no new package.** `@alias/crm` now declares `lucide-react` (`catalog:`, same 1.73.0) for its own icons — a lockfile importer entry only (`pnpm install --frozen-lockfile` passes, no package added). The Médina mockups use the same two fonts (Inter, IBM Plex Sans Arabic), already self-hosted above; their Google Fonts links were removed from the reference copies in `docs/design/medina/`.


### 7.8 T03 — authentication, sessions, company context, policies (2026-12-07, branch `m1/03-auth`)

**No new package.** T03 uses only the ASP.NET Core 10 shared framework (`Microsoft.AspNetCore.App` 10.0.15 runtime: cookie authentication, authorization, antiforgery, rate limiting `Microsoft.AspNetCore.RateLimiting` / `System.Threading.RateLimiting`, problem details) and the packages already recorded in §7.6: `Microsoft.AspNetCore.Identity.EntityFrameworkCore` 10.0.15 (Identity stores on `core.users`, `UserManager`/`SignInManager`), `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` 10.0.15 (key ring in `core.data_protection_keys`), Npgsql 10.0.3 (startup safety probe). Lock files unchanged. OpenAPI document generation (ADR-0008, `Microsoft.AspNetCore.OpenApi`) is not part of T03 and would be a new package row when added.

### 7.9 T06 — Connect runtime core and mock adapter (2026-12-06, branch `m1/06-connect`)

**No new package.** `Directory.Packages.props` is unchanged. The runtime uses BCL only for resilience (`Task.WaitAsync`, `Task.Delay` with `TimeProvider`, `Random.Shared`; no Polly / `Microsoft.Extensions.Resilience`) and `ILogger` / `LoggerMessage.Define` from `Microsoft.Extensions.Logging.Abstractions` 10.0.15 (MIT, published 2026-11-10), which `Alias.Connect.Runtime` already resolves transitively through EF Core 10.0.15 (§7.6). A direct central `PackageVersion` for it was tried and reverted: it rewrote the lock files of `src/core/**` (transitive → central-transitive) outside the task's scope. New test project `tests/Alias.Connect.Tests` uses only `xunit.v3` 4.0.3 (§7.1) — its lock file adds no package beyond those already listed.

### 7.10 T07b/T08 — API client, login, company switcher, accounts screens (2026-12-07, branch `m1/08-accounts-ui`)

**No new package.** `@alias/crm` declares the workspace package `@alias/api-client` (`workspace:*`) — a lockfile importer entry only. `@alias/api-client` gains a second entry point, `@alias/api-client/fixtures` (the in-memory fake API, dev and tests only; never imported by application code, see ESLint `no-restricted-imports` and the CRM `check-dist` markers). The client uses the platform `fetch`, `Headers`, `URLSearchParams`, `crypto.randomUUID` and `Intl`; no router, form or HTTP library was added.

### 7.11 T04 — audit service, audit read API, company guard, unit of work (2026-12-22, branch `m1/04-audit`)

**No new package.** T04 uses only the .NET 10 shared frameworks and packages already recorded: `System.Threading.RateLimiting` (`FixedWindowRateLimiter`, BCL, denial flood control), `System.Text.Json` (`Utf8JsonWriter`, `changes` serialisation), `Microsoft.Extensions.Options` configuration binding and `IExceptionHandler` (ASP.NET Core shared framework), EF Core interceptors and options extensions (`Microsoft.EntityFrameworkCore.Relational`, §7.6) and `NpgsqlDataSource` (Npgsql, §7.6, already a transitive dependency of the EF provider). No `Directory.Packages.props` or lock-file change; `dotnet restore --locked-mode` passes.

### 7.12 T05 — CRM accounts API, idempotency, OpenAPI document (2026-12-26, branch `m1/05-accounts-api`)

One new package (approved by the lead, 2026-12-07 and 2026-12-26), used by `Alias.Crm.Host` only. Versions, dates and licences read from nuget.org on 2026-12-26; both are older than 14 days and restore with no NuGet audit warning.

| Package | Version | Published | License | Used by | Purpose |
|---|---|---|---|---|---|
| Microsoft.AspNetCore.OpenApi | 10.0.16 (same patch as the other ASP.NET Core and EF packages) | 2026-12-08 | MIT | Crm.Host | generates `openapi/crm.v1.json` in process (ADR-0008); no `/openapi` endpoint is mapped |
| Microsoft.OpenApi (transitive) | 2.13.0 (lowest version of the range `[2.13.0, 3.0.0)`) | 2026-10-19 | MIT | Crm.Host | OpenAPI document model and JSON writer |

`Alias.Crm` now references the ASP.NET Core shared framework and `Alias.Core.AspNetCore` (project reference, allowed by ADR-0002), because its endpoints live in the module. Its lock file and those of the projects above it change for that reason; no other package was added.

### 7.13 T06b — Connect HTTP endpoints and host composition (2026-12-26, branch `m1/06b-connect-api`)

**No new package.** `Directory.Packages.props` is unchanged. `Alias.Connect.Runtime` now references `Alias.Core.Audit`, and `Alias.Crm.Host` references `Alias.Connect.Adapters.Mock` (renamed from `Alias.Connect.Mock`, ADR-0014). The lock files change for these project references only.

### 7.14 T09a — container image and demo (2026-12-26, branch `m1/09a-demo-package`)

**No new NuGet or npm package.** Two new projects: `tools/Alias.HealthProbe` (in the image, no package) and `tools/Alias.DemoSetup` (demo only).

| Image (pinned in `deploy/crm-host.Dockerfile`) | Digest | Image built | License | Ships? | Purpose |
|---|---|---|---|---|---|
| `mcr.microsoft.com/dotnet/aspnet:10.0.16-noble-chiseled-extra` | `sha256:d423e62c…a400a8` | 2026-12-15 | .NET: MIT; Ubuntu packages: see below | **yes** | runtime with ICU and time zones; no shell, no package manager, non-root |
| `mcr.microsoft.com/dotnet/sdk:10.0.405-alpine3.24` | `sha256:044eb0d1…a0193e` | 2026-12-08 | MIT; Alpine packages | build only | same SDK as `global.json`. Not `-noble`: that image was rebuilt on 2026-12-24, inside the 14 days |
| `node:24.14.0-alpine3.23` | `sha256:7fddd9dd…df114` | 2026-02-24 | MIT; Alpine packages | build only | same Node.js as `.node-version`; pnpm 12.8.1 from npm |

- The demo's database is the `postgres` image of §7.6, same digest. Trivy 0.76.2 on 2026-12-26: 1 CRITICAL and 70 HIGH (open, no exception). The CRITICAL and 29 HIGH are in `gosu`, which the demo does not run; the others are in system libraries. A new digest also changes the integration tests.
- **Known vulnerabilities:** none HIGH or CRITICAL in the shipped image on 2026-12-29 (27 MEDIUM). The 9 HIGH of the first version (8 in the .NET runtime 10.0.15, 1 in glibc) were closed by `10.0.16-noble-chiseled-extra`.
- **Licences (open):** the Ubuntu packages of the runtime image (glibc, GCC runtime libraries and others) carry GPL and LGPL licences, which the policy in `trivy.yaml` refuses. That policy was written for application dependencies. The owner decides before an image is given to a customer.
- When the SDK or Node.js pin changes, change these images too. Dependabot does not cover them.

### 7.15 T09c — end-to-end tests (2026-12-27, branch `m1/09c-e2e`)

Test tools only (`tests/e2e`), never part of the product or its image. Licences read from the npm registry and from the installed packages.

| Package | Version | Published | License | Purpose |
|---|---|---|---|---|
| `@playwright/test` | 1.65.2 | 2026-12-01 | Apache-2.0 | end-to-end tests; brings `playwright` and `playwright-core` 1.65.2 (Apache-2.0, same day). 1.66.1 is from 2026-12-17, too young |
| `@axe-core/playwright` | 4.14.0 | 2026-10-15 | MPL-2.0 (development only) | accessibility checks with the `axe-core` 4.14.0 of the unit tests. 4.14.1 would add a second `axe-core` |

- The lock file gains these four packages and nothing else. None runs an install script.
- **Browsers:** Playwright 1.65.2 fixes the builds: Chromium 159.0.8154.6 (headless shell), Firefox 159.0, WebKit 27.2. `run.mjs` downloads them from Playwright's server. They are not in the lock file, and no gate scans them. Playwright does not check a hash of the download: the only protection is HTTPS. A known risk, accepted in the review of T09c (L-4).
- When Playwright is updated, the browsers change with it. Update `@axe-core/playwright` and `axe-core` together.
