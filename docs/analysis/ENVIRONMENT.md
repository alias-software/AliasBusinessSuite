# Development environment inspection

Inspected 2026-11-25 (read-only; no global settings changed). Machine: Windows 11 Pro 10.0.26300, Intel Core Ultra 7 155U, 15.5 GB RAM, C: 221 GB free, D: 265 GB free.

## Toolchain found

| Tool | Version found | Needed for | Status |
|---|---|---|---|
| Claude Code | 2.1.158 | all work | OK |
| Git | 2.55.0.windows.5 (`core.autocrlf=true`) | VCS | OK — add `.gitattributes` to normalise line endings |
| .NET SDK | 10.0.405 (pinned since 2026-12-29; 10.0.404 also installed; 10.0.400/10.0.401 installed 2026-11-25, see updates below) | ASP.NET Core backend | OK — .NET 10 is the current LTS; pin via `global.json` |
| Node.js | 24.14.0 | frontend tooling | OK (Node 24 LTS line) |
| npm / pnpm | 11.9.0 / 12.8.1 | packages | OK — pnpm proposed |
| PostgreSQL | 18 (Windows service `postgresql-x64-18`, running) | local dev DB | OK for dev; `psql` not on PATH |
| Docker CLI / Compose | 29.9.3 / v5.7.1 | Testcontainers, scanners, demo | **Engine not running** (Docker Desktop daemon pipe missing) |
| WSL | 2, default distro Ubuntu | Docker backend | OK |
| Python | 3.14.8 | hooks of some plugins only | OK |
| PowerShell | 7.7.0 | scripts | OK |
| VS Code | 1.147.0 | IDE | OK |
| Playwright | 1.65.1 resolvable via npx (downloaded to npm cache during this check; no browsers installed) | e2e | Install per-project at scaffold |
| GitHub CLI `gh` | not installed | PR workflow | Needed only if GitHub is chosen |
| gitleaks / semgrep / trivy | not installed | secret / SAST / container scans | Proposal: run as pinned Docker images (no global install) |
| typescript-language-server / csharp-ls | not installed | LSP plugins | Global install requires approval |

Also present but unrelated to ALIAS: Oracle XE 21c, SQL Server 2025 client tools (useful later for Sage 100 sandbox), Memurai (Redis-compatible), Tailscale, Stormshield VPN client, Java 21, PHP, Ollama.

## Claude Code configuration found
- User plugins: `superpowers@superpowers-dev` 7.0.0, `ui-ux-pro-max@ui-ux-pro-max-skill` 2.15.0. Marketplaces: claude-plugins-official, superpowers-dev, ui-ux-pro-max-skill.
- User MCP: `Exceed` (local SQLite, unrelated project), claude.ai connectors (Claude Docs, Google Calendar connected; Gmail, Drive need auth). Project agents list their tools explicitly, so they do **not** receive these MCP tools (verified, see STATUS.md).
- User settings: model opus, effort medium; no bypass mode configured.
- No project `.claude/` existed before this session.

## Repository state found
- Git repo initialised, branch `master`, **no commits**, **no remote**. CLAUDE.md context names `main` as the main branch.
- Content: specification pack only (CLAUDE.md, START.md, README.md, STATUS.md, docs/, products/). No source code.

## Docker verification (A-01) — 2026-11-25, after the owner started Docker Desktop
| Check | Command | Actual result |
|---|---|---|
| Engine | `docker info` | server 29.9.3, OSType linux, kernel 6.18.33.2-microsoft-standard-WSL2, context `desktop-linux`, 14 CPUs, 8,063,705,088 bytes (~7.5 GiB) RAM |
| Compose | `docker compose version` | v5.7.1 |
| Linux containers | `docker run --rm hello-world` | "Hello from Docker!" |
| PostgreSQL 18 | `docker run postgres:18-alpine` + `pg_isready` + `select version()` | PostgreSQL 18.7 on x86_64-pc-linux-musl; container stopped and removed |
| Scanner / Testcontainers images reachable | `docker manifest inspect` (no pull) | zricethezav/gitleaks, semgrep/semgrep, aquasec/trivy, testcontainers/ryuk:0.11.0 — all available |
| Resources | `docker system df` | 6 images 2.3 GB; 3 pre-existing running containers from other work (not touched); 21.45 GB reclaimable build cache; 1.3 GB reclaimable volumes |
Not yet verified: the .NET Testcontainers integration test itself (needs M1 code; runs on M1 day 2). Licensing: Docker Desktop Personal (owner confirmed eligibility, D-13). Owner rule: at most two build-heavy agents at once; never replace mandatory PostgreSQL integration tests with mocks.

## .NET update (D-20) — 2026-11-29
`winget install Microsoft.DotNet.SDK.10 --version 10.0.404` (run by the lead, installer hash verified). Installed side by side afterwards (`dotnet --list-sdks`, `dotnet --list-runtimes`, `winget list --id Microsoft.DotNet`):

| Component | Versions installed | Selected for ALIAS |
|---|---|---|
| .NET SDK (winget id `Microsoft.DotNet.SDK.10`) | 10.0.404 (10.0.400 and 10.0.401 removed 2026-11-30, D-22) | 10.0.404 (`global.json`, `rollForward: disable`) |
| Microsoft.NETCore.App / Microsoft.AspNetCore.App / Microsoft.WindowsDesktop.App | 10.0.15 (10.0.11 and 10.0.12 removed with their SDK bundles 2026-11-30) | 10.0.15 (highest patch; checked >= 10.0.15 by the "toolchain versions" gate) |

The runtimes are components of the SDK bundles (no separate `Microsoft.DotNet.Runtime.10` / `AspNetCore.10` / `DesktopRuntime.10` winget packages): 10.0.11 came with SDK 10.0.400, 10.0.12 with SDK 10.0.401, 10.0.15 with SDK 10.0.404. Removal of the old versions is owner decision D-22 (uninstall the SDK bundles 10.0.400 and 10.0.401; their runtimes go with them unless another bundle references them). Also found: Visual Studio Build Tools 2026 18.10 (no .NET SDK component; MSBuild resolves SDKs from `C:\Program Files\dotnet`) and SSMS 22, which ships its own private .NET runtimes (10.0.12, 8.0.31) under its install directory, independent of the shared installation.


**D-22 executed 2026-11-30 ~15:50 UTC (lead):** `winget uninstall --id Microsoft.DotNet.SDK.10 --version 10.0.400 --exact` and `… --version 10.0.401 --exact` → both "Successfully uninstalled"; `dotnet --list-sdks` = 10.0.404 only; `dotnet --list-runtimes` = Microsoft.AspNetCore.App / NETCore.App / WindowsDesktop.App 10.0.15 only. Pre-check found nothing else needing the old versions (Alias BI global.json rollForward latestPatch; VS Build Tools 2026 has no .NET component; SSMS 22 ships private runtimes). Re-verified after removal: `bash scripts/ci.sh` and `pwsh -NoProfile -File scripts/ci.ps1` PASS 19/19 (exit 0) on T07a 7b7460b from a full clone (Docker 29.9.3; an earlier run failed only because Docker Desktop was not running), dotnet test 128/0.

## Consequences / actions
1. ~~Start Docker Desktop~~ — done and verified 2026-11-25 (see above). Keep it running throughout M1.
2. 15.5 GB RAM: limit to **2 parallel worktrees/agents** running builds at once; Docker + Playwright + two .NET builds is the practical ceiling.
3. Rename `master` → `main` before the first commit (unborn branch, nothing to lose) — needs approval.
4. Choose a private remote and CI host (open decision D-08).
