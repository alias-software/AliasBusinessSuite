# M1 · T01 — Repository scaffold, pinned toolchain and CI gates (Day 1)

- Owner agent: `devops` · Reviewer: `code-reviewer` (+ `security-reviewer` for the CI/security tooling)
- Branch: `m1/01-scaffold` (based on `m0/github-setup`, rebased onto `main` after PR #1 is merged)
- Started: 2026-11-27 · Source: docs/milestones/M1-crm-vertical-slice.md §6 day 1, ADR-0002, ADR-0003, ADR-0008, ADR-0009, docs/REVIEW-GATES.md, docs/DEPENDENCIES.md
- Acceptance link: AT-M1-15 (local CI script runs every deterministic gate available at this stage)

## Scope (in)
1. **Toolchain pins**: `global.json` (SDK 10.0.4xx band, `rollForward: latestPatch`), `.node-version` (24), root `package.json` with `packageManager` (pnpm, exact) and `engines`.
2. **.NET solution** `AliasBusinessSuite.slnx` with the projects of ADR-0002 (`src/core/*`, `src/connect/*`, `src/crm/Alias.Crm`, `src/crm/Alias.Crm.Host`, `tests/Alias.Core.Tests`, `tests/Alias.Crm.Tests`, `tests/Alias.Crm.IntegrationTests`, `tests/Alias.Architecture.Tests`). Project references follow the ADR-0002 dependency rules. **No domain logic, entities, auth or migrations** (those are T02–T06).
   - `Alias.Crm.Host`: minimal ASP.NET Core host exposing only an anonymous liveness endpoint (`GET /health/live` → 200), explicitly marked anonymous so a later deny-by-default fallback policy does not hide it.
   - `Directory.Build.props`: `net10.0`, nullable, implicit usings, `TreatWarningsAsErrors`, `AnalysisLevel` latest-recommended, `EnforceCodeStyleInBuild`, deterministic builds, `RestorePackagesWithLockFile`, `ContinuousIntegrationBuild` when `CI=true`.
   - `Directory.Packages.props` (central package management) with only packages needed today; `nuget.config` with nuget.org only and package source mapping; NuGet lock files committed.
   - Tests: one meaningful smoke test per unit-test project; `Alias.Architecture.Tests` enforcing ADR-0002 dependency rules by inspecting assembly references (Core references no product/Connect; CRM never references `Alias.Connect.Mock` or any adapter; Connect.Abstractions references no product); `Alias.Crm.IntegrationTests` with a `WebApplicationFactory` test hitting `/health/live` (no database yet — PostgreSQL/Testcontainers arrive in T02).
3. **Web workspace** (pnpm): `web/apps/crm` (Vite + React + TypeScript strict), `web/packages/ui`, `web/packages/i18n`, `web/packages/api-client` as minimal buildable packages. ESLint (flat config, typescript-eslint, react-hooks), Prettier, Vitest with one real test per package. **No Tailwind, design tokens or screens yet** (T07). No placeholder UI beyond a minimal app root.
4. **`scripts/ci.ps1` and `scripts/ci.sh`** — identical gates, each printing PASS/FAIL, overall non-zero exit on any failure, summary table at the end. A gate that cannot run (e.g. Docker unavailable) is **FAIL (NOT RUN)**, never skipped silently.
   - .NET: `dotnet restore --locked-mode`, `dotnet format --verify-no-changes`, `dotnet build -c Release`, `dotnet test -c Release --no-build`.
   - Web: `pnpm install --frozen-lockfile`, `pnpm -r lint`, `pnpm -r typecheck`, `pnpm -r test`, `pnpm -r build`.
   - Security (pinned Docker images, repo mounted **read-only**): gitleaks (v8.30.1, full working tree and git history), Semgrep CE (pinned image; rule packs for C#, TypeScript, React, secrets, plus ALIAS custom rules in `.semgrep/alias.yml`: no raw SQL string interpolation in EF (`FromSqlRaw`/`ExecuteSqlRaw` with interpolation/concatenation), no `dangerouslySetInnerHTML`, no `IgnoreQueryFilters` outside an explicit allow-list path), Trivy filesystem scan (vulnerabilities HIGH/CRITICAL fail) and Trivy licence scan with a denied-licence list (AGPL, GPL, SSPL, Commons Clause, non-commercial), and a CycloneDX SBOM written to `artifacts/` (git-ignored).
5. **GitHub**: `.github/workflows/ci.yml` (pull_request + push to main) — `permissions: contents: read`, concurrency with cancel-in-progress, ubuntu-latest, caching for NuGet and pnpm; jobs run the same gates as the script. **Every action pinned by full commit SHA** with the version in a comment (repo policy enforces SHA pinning). Keep Actions minutes low (GitHub Free: no matrix, no e2e on CI yet). `.github/dependabot.yml` for `nuget`, `npm` and `github-actions` (weekly, grouped, limit 5).
6. `.editorconfig`; `docs/runbooks/DEV-SETUP.md` (exact commands to build/test/run gates locally); `docs/DEPENDENCIES.md` updated with every added package/tool/action: exact version, licence, purpose.

## Rules
- Versions: exact, **published on or before 2026-11-13** (at least two weeks before today); record each in DEPENDENCIES.md. Check licences; respect the avoid list.
- No global installs; no changes to `.claude/**`; no migrations; no secrets; synthetic data only.
- Do not push and do not open PRs (the lead does). Commit on `m1/01-scaffold` with conventional-commit messages.
- Report: files created, exact versions chosen, every command run with its real result, and anything not done.

## Out of scope
Domain model, database, auth, audit, Connect logic, UI screens, Tailwind/design tokens, Playwright e2e (later tasks).
