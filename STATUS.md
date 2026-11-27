# Project status

## Current state
- **Status:** Planning, documentation and tooling setup complete. **Architecture accepted** (ADR-0001…0009, with D-01 corrections), **M1 approved** (D-02). No application code written; no application tests run.
- **Current milestone:** M1 — CRM vertical slice ([docs/milestones/M1-crm-vertical-slice.md](docs/milestones/M1-crm-vertical-slice.md)), 2026-11-30 → 2026-12-11, 21 acceptance tests (AT-M1-01…21).
- **Repository:** https://github.com/alias-software/AliasBusinessSuite (private, org `alias-software`, GitHub Free). `main` pushed (aa5e8c3). All further changes via branch + PR; **only the owner merges** (branch protection unavailable on Free — manual merge control; agents are denied PR merges).
- **Coding:** **not started — waits for the owner's start signal** (Control Room `meta/go`, or explicit instruction in chat).
- **Next task:** owner merges the GitHub-setup PR and answers D-15; then the start signal → M1 day 1 (scaffold, CI workflow with SHA-pinned actions, Dependabot version updates, local CI gates) by the `devops` agent.
- **Blockers:** start signal.
- **Control Room (shared tracker with the product owner):** https://claude.ai/artifact/V1FjeP84Fam9eNGax2tcA2 — source `docs/tracker/control-room.html`. Its database holds approvals/answers (`items`), the start signal (`meta/go`), plan (`tasks`, `roadmap`), review `findings` and `messages`. **At the start of every session, read `items`, `meta/go` and `messages` with the ArtifactData tool**, set `ackAt`/`ackNote` on items you have read, reply in `messages`, and keep `tasks`/`findings`/`meta/state` in sync with this file. Coding starts only when `meta/go.go == true` (or the owner says so in chat).
- **Session-start checks:** Playwright MCP and Context7 tools are available (owner completed the /mcp step on 2026-11-25); frontend-design skill listed; confirm security-guidance hooks run; `node .claude/hooks/test-hooks.mjs` passes. Note: the ArtifactData tool was not available in the session after the restart — if it is missing, ask the owner to re-enable it so the Control Room can be read.

## Where things are
| What | File |
|---|---|
| Owner decisions (durable record) | [docs/decisions/2026-11-25-owner-decisions.md](docs/decisions/2026-11-25-owner-decisions.md) |
| ADRs (0001–0009 Accepted; 0010–0011 Proposed) | [docs/adr/README.md](docs/adr/README.md) |
| M1 plan + acceptance tests | [docs/milestones/M1-crm-vertical-slice.md](docs/milestones/M1-crm-vertical-slice.md) |
| Review/CI gates + **pre-production gate register (PP-01…10)** | [docs/REVIEW-GATES.md](docs/REVIEW-GATES.md) |
| Threat model M1 | [docs/threat-models/M1-core-connect-crm.md](docs/threat-models/M1-core-connect-crm.md) |
| Dependency/license inventory | [docs/DEPENDENCIES.md](docs/DEPENDENCIES.md) |
| Claude agents/skills/hooks/plugins (installed versions) | [docs/CLAUDE-TOOLING.md](docs/CLAUDE-TOOLING.md) |
| Environment + Docker verification | [docs/analysis/ENVIRONMENT.md](docs/analysis/ENVIRONMENT.md) |
| CRM V1 inputs (pilots, perf baseline) | [docs/product/CRM-V1-INPUTS.md](docs/product/CRM-V1-INPUTS.md) |
| ERP targets | [docs/product/CONNECT-ERP-TARGETS.md](docs/product/CONNECT-ERP-TARGETS.md) |
| Compliance plan (legal review by 31 Jan 2027) | [docs/compliance/COMPLIANCE-PLAN.md](docs/compliance/COMPLIANCE-PLAN.md) |
| Design brief | [docs/design/DESIGN-BRIEF.md](docs/design/DESIGN-BRIEF.md) |
| Gap analysis (original) | [docs/analysis/GAP-ANALYSIS.md](docs/analysis/GAP-ANALYSIS.md) |

## Open decisions
- D-05 partially open: Sage X3 V12 patch level + API licensing, Sage 100 versions + Objets Métiers licensing, sandbox access (needed before January connector work).
- D-07 open: cloud region (after legal review D-12).
- D-11 partially open: Alias AI / PB repository locations (before the May review).
- Weekly capacity review (D-06): one human owner, 15–20 h/week.

## Handovers (newest first)

### 2026-11-27 — M1 T01 scaffold (day 1) — branch `m1/01-scaffold` — `devops` agent
- Completed (brief docs/milestones/M1-tasks/T01-scaffold.md): `global.json`, `.node-version`, root `package.json` (`packageManager` pnpm@12.8.1, `engines`); `AliasBusinessSuite.slnx` with the ADR-0002 projects; `Directory.Build.props`, `Directory.Packages.props`, `nuget.config`, NuGet lock files; `Alias.Crm.Host` with anonymous `GET /health/live`; unit/architecture/integration tests; pnpm workspace (`web/apps/crm`, `web/packages/{ui,i18n,api-client}`) with ESLint, Prettier, Vitest; `scripts/ci.ps1` + `scripts/ci.sh`; `.semgrep/alias.yml` (+ rule tests), `trivy.yaml` licence policy; `.github/workflows/ci.yml`, `.github/dependabot.yml`; `.editorconfig`; docs/runbooks/DEV-SETUP.md; docs/DEPENDENCIES.md §7. No domain logic, auth, database or migrations.
- Actual results (committed state, 2026-11-27): `bash scripts/ci.sh` → **CI RESULT: PASS (17 gates)**; `pwsh scripts/ci.ps1` → **CI RESULT: PASS (17 gates)**. dotnet build 0 warnings; dotnet test 16/16; Vitest 10/10 (4 packages); gitleaks 7 commits + 172 files, no leaks; semgrep rule tests 3/3, scan 141 rules / 169 files, 0 findings; Trivy 0 HIGH/CRITICAL (1 MEDIUM, see below), licences 0 UNKNOWN/HIGH/CRITICAL; SBOM CycloneDX 1.7, 314 components. Negative checks run: forbidden `Alias.Crm → Alias.Connect.Mock` reference fails the architecture test; planted fake token fails gitleaks; GPL-3.0/SSPL-1.0 fail the licence gate; failing semgrep rule test exits 1. Host started with `dotnet run` → `/health/live` 200 "Healthy".
- Known issues: minimatch 10.2.6 (dev, via eslint) CVE-2026-118764 MEDIUM, fix only in 11.x — needs owner/date (REVIEW-GATES §4). Semgrep registry packs and the Trivy DB are fetched at run time (not version-pinned). Optional platform npm binaries not installed on the scanning OS have no licence data in Trivy. The GitHub workflow has not run yet (no push from this task).
- Decisions needing approval: **EX-01** (CA1716 namespace-only configuration, docs/REVIEW-GATES.md §5). Deviations from the brief: `.node-version` exact 24.14.0 and runner `ubuntu-24.04` (no floating versions); eslint 10.14.0 (10.15.0 inside the 14-day window).
- Environment note: Docker Desktop was not running at task start; started it locally (`Docker Desktop.exe`).
- Next task: code-reviewer + security-reviewer review of this branch; lead pushes/opens the PR; owner decides EX-01 and the minimatch item.

### 2026-11-25 (c) — GitHub setup (D-08) — branch `m0/github-setup`
- Completed: owner created org `alias-software`; Claude created private repo `alias-software/AliasBusinessSuite`, set a repo-local git credential helper (`gh auth git-credential`), added `origin`, pushed `main` (aa5e8c3; owner confirmed the push prompt). Applied settings: squash-only merges, no auto-merge, delete branches on merge, wiki/projects off, Dependabot alerts + security updates on, workflow token read-only and cannot approve PRs, full-SHA action pinning required.
- Commands and actual results: `gh api orgs/alias-software` → plan `free`; `gh repo view` → PRIVATE, empty; `git push -u origin main` → `* [new branch] main -> main`; GET branch protection and GET rulesets → **403 "Upgrade to GitHub Pro or make this repository public"**; `security_and_analysis` → not available; `node .claude/hooks/test-hooks.mjs` → **122 passed, 0 failed** (8 new GitHub cases).
- Decisions: manual merge control (D-08 fallback); guard-commands denies PR merges by agents and asks for GitHub settings/release/secret changes and non-GET API calls. Dependabot version-update config and the CI workflow come with M1 day 1 (they need the scaffold).
- Known limitation (again observed): guard-commands matches text anywhere in a command line, so it blocked a documentation script that merely mentioned the merge command; such scripts are run from a file.
- Next task: owner reviews and merges the PR for this branch.

### 2026-11-25 (b) — M0 documentation and setup — `main`
- Completed:
  - Read all 16 owner answers in the Control Room; acknowledged each; recorded them in docs/decisions/2026-11-25-owner-decisions.md.
  - D-01 corrections written into ADR-0002/0004/0005/0006/0007/0008 with **[M1]** vs **[PP-xx]** tags; ADR-0001…0009 marked Accepted; ADR-0009 fonts/brand; ADR-0011 hosting constraints.
  - M1 milestone: approved status + owner conditions, D-10 field rules, 6 new acceptance tests (AT-M1-16…21), revised day plan, no-cut rule and schedule-risk procedure.
  - Threat model: new rows T7, T8, E5, E6, S4, I7; T5 strengthened; residual risks mapped to PP gates. REVIEW-GATES: GitHub rules (D-08) and pre-production gate register PP-01…PP-10.
  - New docs: CRM-V1-INPUTS (D-09), CONNECT-ERP-TARGETS (D-05), COMPLIANCE-PLAN (D-12), DESIGN-BRIEF (D-14). ENVIRONMENT: Docker verification. DEPENDENCIES: D-13 closed, installed tools, DataProtection package, SBOM.
  - Reviewer hardening: new hooks `readonly-shell.mjs`, `path-scope.mjs`, `guard-context7.mjs`; attached in agent frontmatter **and** as `agent_type`-keyed backstops in settings.json.
  - Installed (D-03, pinned ≥ 2 weeks old): plugins security-guidance 2.0.21, frontend-design 1.1.1, typescript-lsp 1.0.0, csharp-lsp 1.0.0, context7 (project scope); typescript-language-server 6.0.3 + typescript 6.0.3 (global npm into %APPDATA%
pm); csharp-ls 0.28.0 (global dotnet tool); Playwright MCP 0.0.85 in `.mcp.json` (Edge, headless, isolated, localhost-only). GitHub CLI 2.103.3 (winget, user scope; D-08).
- Commands run and actual results:
  - Docker (A-01): engine 29.9.3 / WSL2 / 14 CPU / ~7.5 GiB; Compose v5.7.1; hello-world OK; postgres:18-alpine → PostgreSQL 18.7; gitleaks/semgrep/trivy/ryuk images reachable.
  - `node .claude/hooks/test-hooks.mjs` → **114 passed, 0 failed**.
  - Live hook enforcement (fresh `claude -p` process, edits auto-accepted): main-thread probe agent and Agent-tool subagent — Write to src/ **blocked**, `echo > src/…` **blocked**, in-scope write and `git status` allowed. Hook input carries `agent_type` (verified via a temporary debug line, since removed). Probe agent and probe files deleted.
  - `code-reviewer` dispatched from this (pre-existing) session was **not** restricted (stale definitions) — reported by the agent itself; fixed with the settings.json backstop. `performance` and `code-reviewer` agents declined to run write probes on instruction (correct behaviour).
  - `typescript-language-server --version` → 6.0.3; LSP initialize answered with capabilities. `csharp-ls --version` → 0.28.0; LSP initialize OK (24 capabilities).
  - Playwright MCP over stdio: initialize OK (Playwright 1.66.0-alpha-2026-11-09), tools/list → 25 tools.
  - `claude mcp list`: playwright "Pending approval", context7 "Needs authentication" (owner steps).
  - `gh --version` → 2.103.3; `gh auth status` → not logged in.
- Review findings: none new beyond the code-reviewer finding above (fixed). Planning docs not yet agent-reviewed (recommended at M1 kick-off: architect + security-reviewer pass on the corrected ADRs).
- Decisions: all owner answers recorded; GitHub MCP plugin deferred until a fine-grained PAT exists (gh CLI covers the need).
- Known limitations: main-thread (lead) not restricted by agent hooks; Context7 guard is pattern-based; security-guidance plugin behaviour verified only after next restart.
- Next task: owner one-time steps, then start signal → M1 day 1.


### 2026-11-25 (a) — M0 planning — `master` (no commits)
- Completed:
  - Read all specification Markdown (CLAUDE.md, START.md, README.md, STATUS.md, docs/*, products/*).
  - Inspected environment read-only (results in ENVIRONMENT.md). Side effect: `npx playwright --version` downloaded playwright 1.65.1 into the npm cache (no project or global install).
  - Created 11 project subagents in `.claude/agents/`, 4 project skills in `.claude/skills/`, 3 hooks in `.claude/hooks/` registered in `.claude/settings.json`, plus `.gitignore` and `.gitattributes`.
  - Wrote gap analysis, ADR-0001…0011 (Proposed), dependency/license inventory, M1 threat model, review/CI gates, Claude tooling doc, M1 milestone plan with 15 acceptance tests.
- Files changed: `.claude/**`, `.gitignore`, `.gitattributes`, `docs/adr/**`, `docs/analysis/**`, `docs/milestones/**`, `docs/threat-models/**`, `docs/DEPENDENCIES.md`, `docs/REVIEW-GATES.md`, `docs/CLAUDE-TOOLING.md`, `STATUS.md`. Existing spec files unchanged.
- Commands run and actual results:
  - `node .claude/hooks/test-hooks.mjs` → final `52 passed, 0 failed` (history: 29/1 → order-dependent prod-DB rule fixed → 30/0 → +2 bypass-flag cases 32/0 → +20 security-review regressions 52/0).
  - `claude -p "<list your tools>" --agent <name>` for all 11 agents → each reported exactly the tools in its frontmatter; no MCP tools exposed.
  - The hooks were live during the session: guard-files blocked two of my own edits (comment contained a literal password-assignment pattern); guard-commands blocked two reviewer launches because the quoted prompt prose mentioned bypass flags / delete commands (false positives — one regex narrowed; reviewer prompts now passed via stdin file).
- Review findings (security-reviewer, headless `claude -p --agent security-reviewer`, separate context) on hooks/settings/.gitignore:
  - G1 High (PowerShell/cmd recursive deletes unguarded), G2 Med (shell reads of secret files), G3 Med (uploads/scp/nc), G4 Med (`git -C … push` bypass), G5 Low (system paths), G6 Low (.gitignore key/publish-profile patterns), G7 Info (pattern-based) → all **fixed**, confirmed by re-review (verdict: no Critical/High).
  - N1 Info (pipeline delete `Get-ChildItem … | Remove-Item`), N2 Info (`rm -rf *` relies on cwd) → **accepted** as pattern-matching limits.
  - Planning docs (ADRs, threat model) not yet agent-reviewed — recommended once direction is approved.
- Decisions made: none accepted; all ADRs Proposed. Plugins/MCP **not** installed pending D-03.
- Known limitations: hooks do not inspect files written via shell commands (gitleaks in CI covers this); guard-commands matches text anywhere in a command line, so prose in quoted arguments can trigger it (pass long prompts via a file on stdin); pipeline-style deletes (N1) not caught; reviewer agents keep Bash (read-only by instruction, not technically enforced); agent tool verification is the agent's self-report.
- Session note: agents created mid-session are not available to the Agent tool until Claude Code restarts; until then run them with `claude -p --agent <name> < prompt.txt`. **Restart Claude Code before M1** so the lead can dispatch project agents directly.
- Product owner instruction (2026-11-25): prepare only — **do not start coding until the product owner says so.**
- Next task: product-owner approval of D-01…D-04 and explicit go, then M1 day 1.

## Handover template
Use the `handover` skill: date / milestone / branch / completed work / files changed / actual test commands and results / security findings / decisions / blockers / next task.
