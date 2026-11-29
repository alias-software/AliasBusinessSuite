# Project status

## Current state (2026-11-29 ~12:20 UTC)
- **M1 in progress** (started 27 Nov; target 11 Dec, contingency to 15 Dec per D-15). Architecture accepted (ADR-0001…0009, 0012 in principle). Repo: https://github.com/alias-software/AliasBusinessSuite (private, GitHub Free: owner merges every PR; agents are denied merges).
- **Done:** T01 scaffold + 19 CI gates — PR #2 merged (1cd28dd).
- **T02 database (branch `m1/02-schema`, HEAD after this commit; PR #3):** five review rounds done (T02-handover.md "Review round 1–4" + final checks). Round 3 found 1 HIGH (R3-01, superuser connection reading migrator-owned objects) → fixed 157007b plus search_path pin, event-trigger checks; round 4 Lows fixed 6297a18/0483201 (required vs allowed default ACLs, `event_triggers=off` on PG17+, SQL invariant test). Final checks: code APPROVE WITH NITS, security no Critical/High. **Lead-verified on 5f9765c: `bash scripts/ci.sh` PASS 19/19, `pwsh -NoProfile -File scripts/ci.ps1` PASS 19/19, dotnet test 128 / 0 failed.** NEXT: owner reviews and squash-merges PR #3 (check GitHub Actions green first). Follow-ups (in handover): T03 MANDATORY host-startup assertion `SHOW session_replication_role = origin`; F-6 for T06; R3-3 + R5-01/R5-02/R5-03/N-a/N-b; owner decision D-21 (3 proposed gates).
- **T07a web foundation (worktree `.claude/worktrees/m1-07a`, branch `m1/07a-web-foundation`):** `frontend-ui` agent stopped mid-work at the 93% pause; 24 files UNCOMMITTED, unreviewed (i18n gate was passing). NEXT (only after T02 is in PR): start a new `frontend-ui` agent in that worktree with docs/milestones/M1-tasks/T07a-web-foundation.md, telling it to inspect `git status` there, keep/repair the WIP and commit in small steps.
- **D-20 (owner-approved) — PC part DONE 2026-11-29 11:50 UTC:** `winget install Microsoft.DotNet.SDK.10 --version 10.0.404` (installer hash verified) → SDKs 10.0.400/401/404, runtimes 10.0.11/12/15 side by side. NEXT (separate branch after PR #3): pin 10.0.404 in global.json + CI setup-dotnet, add a CI runtime-version check (>= 10.0.15), update DEPENDENCIES §7.6. Removing the old runtimes/SDKs is owner decision **D-22** (Control Room).
- **Usage guard — FIXED 2026-11-28 ~20:45 UTC (verified, not yet owner-confirmed in a real limit):** `.claude/hooks/usage-estimator.mjs` now (1) anchors 5-hour windows on real reset times parsed from Claude Code's synthetic limit-error messages (`resets 8:30pm (Africa/Casablanca)`), plus manual anchors (`--anchor-reset ISO`); (2) turns every logged limit error into a 100% calibration point and uses the lowest capacity of the last 7 days (points: 27 Nov 21:34 = 12.73M units, 28 Nov 13:20 = 13.45M, 28 Nov 17:20 = 10.09M ← used; old manual 93% point kept as `manual-v1`); (3) reports at least 100% while a logged limit is in force; guard thresholds for estimates are now warn 60 / pause 70. `--report` reproduces all three real windows exactly (18:30–23:30, 08:30–13:30, 14:30–19:30 UTC). Hook self-test `node .claude/hooks/test-hooks.mjs`: 205 passed, 0 failed (4 new estimator cases). Daemon restarted (pid file). Limitation: usage outside Claude Code (claude.ai, app, Remote Control) is still invisible between limit errors; owner agreed to avoid it during long sessions.
- **Cost note:** run reviewers/implementers as subagents; keep lead replies short; start a fresh session when context gets long.
- **Control Room:** https://claude.ai/artifact/V1FjeP84Fam9eNGax2tcA2 — read `items`, `meta/go`, `messages` at session start (ArtifactData tool); D-20 acknowledged.
- **Open decisions:** D-05 (ERP versions/sandbox, partly open), D-07 (hosting region, after legal review), D-11 (AI/PB repos, partly open).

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

### 2026-11-28 ~11:15 — PAUSED at 93% of the 5-hour limit (owner report) — `m1/02-schema` + worktree `m1/07a-web-foundation`
- The usage guard did not trigger: the VS Code panel does not run the status line, so no usage snapshot exists. Owner had to flag it.
- Both agents were stopped by the lead mid-work. Their work is UNCOMMITTED and UNREVIEWED:
  - T02 (database agent, main tree, branch m1/02-schema): was writing CoreDbContext; packages not yet referenced (IDE shows missing EF/Identity references). Commits so far: 36bbf2e, 9da28ea (lead).
  - T07a (frontend-ui agent, worktree .claude/worktrees/m1-07a): i18n gate passing; first commit not yet made.
- Resume (after the reset): resume each agent with SendMessage asking it to run `git status`, continue from its brief, commit in small steps; the lead reviews before any PR.
- Open fix: make the pause work in VS Code (see next task); until then the owner tells the lead when usage passes 80%.

### 2026-11-28 — T01 final security review and fixes — `m1/01-scaffold`
- Final security-reviewer pass on `1115564..HEAD`: **no Critical/High**. Fixed by the lead: **F-01 (Medium)** reviewer read-only shell — allow-list shrunk (env, sed, rg, tree, uniq, sort, less/more, date removed; reviewers use Read/Grep tools) and a strict option-by-option `docker run` parse (image at the image position, attached `-v` forms, no `--entrypoint`/`--cap-add`/`--pid`/non-`none` network); **F-02 (Low)** status-line and interrupt scripts resolve `pwsh`/`git` from absolute PATH entries only (lstat-based so Store app aliases work); **F-03 (Low)** interruption notice sanitised, capped at 20 entries and labelled as data; **F-04 (Low)** exception-expiry gate: override refused whenever `CI` or `GITHUB_ACTIONS` is set, impossible dates rejected, Expiry column compared exactly (null ⇔ none/standing), `docs/REVIEW-GATES.md` added to the workflow gate-file summary. F-06 (Info) accepted: usage-guard env overrides are test-only and the guard can only deny.
- Deferred: **F-05 (Info)** narrow the raw-SQL allow-list from the whole `src/core/Alias.Core.Companies/Persistence/` directory to named files when that directory is created (T02); S-06 (T03); N-04 (adapters).
- Results: hook self-test **195 passed, 0 failed**; exception gate cases — normal exit 0, faked 2027-01-01 exit 1 (EX-03 expired), `2026-02-30` refused, §5/JSON expiry mismatch exit 1, override with `CI=false` refused; CI script results in the PR description.

### 2026-11-28 — M1 T01 Low-finding fixes (re-review) — branch `m1/01-scaffold` — `devops` agent
- Re-review: no Critical/High/Medium left; code-reviewer APPROVE WITH NITS. Fixes:
  - **L-A / N-02 raw SQL:** the taint rule is replaced by the sink rule `alias-ef-raw-sql-non-literal`: any `FromSqlRaw` / `ExecuteSqlRaw` / `ExecuteSqlRawAsync` / `SqlQueryRaw(<T>)` call whose SQL argument is not a string literal or constant is a finding — extension-call form, static form (`RelationalDatabaseFacadeExtensions.ExecuteSqlRaw(db.Database, …)`, fully qualified, `using static`). The taint rule was dropped because the sink rule flags a strict superset (keeping both would duplicate findings). Fixtures: 15 `ruleid` (interpolation, concatenation, `+=`, `string.Format`, `StringBuilder.ToString()`, `.Replace(…)`, helper-method result, method parameter, static forms) and 9 `ok` (literal, const local, const field, `FromSql`/`FromSqlInterpolated`/`ExecuteSql`/`SqlQuery` with `$"…"`, literal static form) → `semgrep --test --strict` 3/3. Allow-list probe: the same call under `src/core/Alias.Core.Companies/Persistence/` → not flagged; under `src/crm/Alias.Crm/` → 1 finding.
  - **N-01 nosemgrep:** registry packs also run with `--disable-nosem` → 0 findings on the current tree (nothing to report); EX-02 text updated.
  - **L-D / N-03 exception expiry:** `docs/exceptions.json` (authoritative dates, "still present" checks) + gate "exception expiry" (`scripts/check-exceptions.mjs`) in both scripts. Negative tests with the test-only `ALIAS_EXCEPTIONS_TODAY` (refused when `CI=true`, exit 1): 2027-01-01 → `FAIL: EX-03 expired on 2026-12-31 and the issue is still present`, exit 1; 2026-12-20 → WARN (11 days), exit 0; 2026-12-31 → WARN (0 days), exit 0; 2027-04-01 → EX-03 FAIL + EX-02 review overdue WARN; scratch copy without minimatch in the lockfile, 2027-01-01 → "expired, resolved — remove the exception", exit 0; scratch JSON expiry differing from §5 → FAIL, exit 1; malformed override → exit 1.
  - **L-B:** `csharp_style_prefer_primary_constructors = false:silent` + note in DEV-SETUP (Semgrep 1.185.0 `--strict` cannot fully parse C# 12 primary constructors).
  - **L-C:** gate-file job summary extended (package.json files, `.node-version`, `global.json`, tsconfig files, eslint/prettier config, `nuget.config`, `Directory.Packages.props`, `docs/exceptions.json`, `.semgrep/registry-baseline.txt`, …); `git diff -z` + `read -d ''` loop. Local test of the extracted step: this branch → 44-line list; throwaway repo with `web/apps/my app/package.json` and `scripts/ci helper.sh` → both listed correctly, `other.txt` excluded.
  - **Info:** `actions/cache` path narrowed to `${{ runner.temp }}/trivy-cache/db`.
  - **Nit (139 vs 140):** Semgrep's "Ran N rules" is its CLI scan-plan estimate (planned rules minus rules predicted unused, `scan_report.py`); "executed" is the engine's `--time` list (140 rules, all with match timings). Explained in the log and the job summary rather than forced equal.
- Actual CI results (2026-11-28, HEAD `431ba1e`): `TRIVY_CACHE_DIR=<scratch> bash scripts/ci.sh` → **CI RESULT: FAIL (1 of 19 gates not passed)**; `pwsh scripts/ci.ps1` → **CI RESULT: FAIL (1 of 19 gates not passed)**. All other 18 gates PASS in both, including the new "exception expiry" gate (EX-03 valid until 2026-12-31, 33 days left), semgrep rule tests 3/3, registry scan 0 findings with `--disable-nosem` (148 loaded / 140 executed, baseline 148, missing/new/modified 0), ALIAS rules 0 findings, Trivy 0 HIGH/CRITICAL (EX-03 MEDIUM still visible), licences clean, SBOM written.
- **Gitleaks false positive — resolved by the lead on 2026-11-28:** one prose line in ADR-0012 matched the generic-api-key rule. The line was reworded and the unpushed ADR commit rewritten (history no longer contains it). No exception, baseline or suppression was added.
- Deferred review items (unchanged): **S-06** (Server header off, `UseExceptionHandler` + ProblemDetails, HSTS) → T03; **N-04** (rules for `Alias.Crm.Host` references and forbidden external packages such as Sage SDKs in Core/CRM) → when adapters arrive.

### 2026-11-27 (b) — M1 T01 review fixes — branch `m1/01-scaffold` — `devops` agent
- Reviews: code-reviewer APPROVE WITH NITS; security-reviewer no Critical/High. Fixes applied as assigned by the lead:
  - **S-01/L-01 gitleaks:** `--ignore-gitleaks-allow`, `--gitleaks-ignore-path /nonexistent/…`, `GITLEAKS_CONFIG*` unset; the gate fails if `.gitleaks.toml|.yml|.yaml` / `.gitleaksignore` exists (tracked, untracked or git-ignored at the root); no pipes: `git ls-files` → file with exit check, empty list fails, copied count must equal listed count (172/172).
  - **S-02/S-04 Semgrep:** ALIAS rules run separately with `--disable-nosem` (offline); `--strict` on every invocation. `--strict` surfaced a partial parse of the C# 12 primary constructor in `LivenessEndpointTests.cs` → rewritten with a classic constructor (scan coverage fixed, gate not relaxed).
  - **S-03/L-03 raw SQL:** rule now in taint mode (interpolation / concatenation incl. `+=` / `string.Format|Concat|Join` → SQL argument of `FromSqlRaw|ExecuteSqlRaw|ExecuteSqlRawAsync|SqlQueryRaw`, incl. generic `SqlQueryRaw<T>`); fixtures for variable-built SQL and safe `FromSql`/`FromSqlInterpolated`/`ExecuteSql`/`SqlQuery`/parameterised `*Raw` → `semgrep --test --strict` 3/3.
  - **S-05** Vite `sourcemap: "hidden"` (0 `sourceMappingURL` in `dist/assets/*.js`; the `.map` file stays in `dist/` and must be excluded when the host packages the SPA). **S-08** toolchain gate compares `dotnet --version` with `global.json` `sdk.version`, node with `.node-version`, pnpm with `packageManager`. **S-09** `strictDepBuilds: true` (allow-list empty; lockfile has 0 `requiresBuild` packages; `pnpm install --force` clean). **N-03** `@alias/ui` peer `react ^19.3.0`.
  - **L-02** architecture test: `src/**` projects in `AliasBusinessSuite.slnx` must equal `ExpectedProjects` (architecture tests 10/10).
  - **N-02** CI: Trivy DB cached with `actions/cache` v6.1.0 (`55cc8345…`) via `TRIVY_CACHE_DIR` (container runs as the runner user on Linux); job summary lists changed gate-configuration files.
  - **EX-02 (approved, D-18):** `scripts/semgrep-registry.py` records packs, date, Semgrep version, 148 loaded rule IDs with per-rule SHA-256, sorted-ID SHA-256 and per-pack SHA-256 in `artifacts/semgrep-rules.json` (+ job summary); baseline `.semgrep/registry-baseline.txt` (148 rules).
- Negative tests (throwaway data in containers or the scratchpad; nothing planted was committed):
  - gitleaks: inline `gitleaks:allow` on a fake token — old invocation exit 0 (hidden) → new script `leaks found: 1`, exit 1. Committed `.gitleaks.toml` path allow-list — old exit 0 → new exit 1 (config file present). Git-ignored root `.gitleaksignore` → exit 1; nested `sub/.gitleaks.yml` → exit 1; clean repo → exit 0; empty repo → "git ls-files returned no files", exit 1; non-repo → "git ls-files failed".
  - Semgrep: violation with `// nosemgrep` — default 0 findings → `--disable-nosem` 2 findings, exit 1. Registry baseline: fake ID added to a temp baseline copy → "missing 1 … FAIL", exit 1; altered hash → "modified 1", exit 0; removed line → "new 1", exit 0; unknown pack `p/alias-does-not-exist` → HTTP 404, exit 7.
  - Architecture: extra `src/crm/Alias.Crm.Extra` entry in a temporary slnx edit → `SolutionSourceProjectsMatchExpectedProjects` failed (restored).
  - Toolchain (S-08): temporary `global.json` 10.0.400 (roll-forward selects 10.0.401) → bash rc=1, ps1 FAIL; temporary `.node-version` 24.15.0 → both FAIL; unmodified → PASS (pins restored).
  - Trivy: throwaway `package-lock.json` with lodash 4.17.15 → `Total: 4 (HIGH: 4)` (CVE-2020-8203 …), gate (`convert --severity HIGH,CRITICAL --exit-code 1`) exit 1. Non-root Trivy (`--user 1001:1001`, fresh cache) → exit 0.
- Actual CI results after the fixes (2026-11-27): `TRIVY_CACHE_DIR=<scratch> bash scripts/ci.sh` → **CI RESULT: PASS (18 gates)**; `pwsh scripts/ci.ps1` → **CI RESULT: PASS (18 gates)**. dotnet test 17/17; Vitest 10/10; gitleaks 9 commits + 174/174 files clean; semgrep rule tests 3/3; registry scan 0 findings (148 loaded rules, 140 executed, baseline 148, missing/new/modified 0); ALIAS rules (`--disable-nosem`) 0 findings; Trivy 0 HIGH/CRITICAL (1 MEDIUM = EX-03, still shown); licences clean; SBOM written.
- **EX-03 verifications (2026-11-27):** (1) not in production artefacts — `dotnet publish src/crm/Alias.Crm.Host -c Release` (22 files): 0 `minimatch` hits, no `.js`/`node_modules`; host `bin/Release`: 0 hits; `web/apps/crm/dist` (3 files): 0 hits; `pnpm --filter @alias/crm list --prod --depth Infinity` → react, react-dom, scheduler (+ workspace i18n), no minimatch. Consumers in the lockfile: only `eslint` 10.14.0, `@eslint/config-array` 0.23.5, `@typescript-eslint/typescript-estree` 8.72.2 (all devDependencies). (2) no untrusted glob patterns — `eslint.config.js` globs are three static literals (`ignores: ["**/dist/**", "**/coverage/**", "**/node_modules/**"]`, `files: ["**/*.{ts,tsx}"]`); every package runs the fixed command `eslint . --max-warnings 0`; no `allowDefaultProject` globs. Patterns change only through a reviewed PR to repository files (a PR author can already run code in CI; the job has `timeout-minutes: 30`). Conclusion: not exposed to untrusted patterns.
- Known issues: **EX-02** registry packs float (approved standing exception; quarterly review from 2027-03-31). **EX-03** minimatch 10.2.6 CVE-2026-118764 Medium, ESLint tooling only — approved temporary acceptance (D-17), owner security-reviewer, remediation devops, **expires 2026-12-31, no automatic extension**, target 11.0.1+; conditions in docs/REVIEW-GATES.md §5. Trivy DB downloaded at run time (cached in CI). Optional platform npm binaries without local licence data. The GitHub workflow has not run yet.
- Deferred review items (see the 2026-11-28 entry): **S-06** (Server header off, `UseExceptionHandler` + ProblemDetails, HSTS) → T03. **N-04** (architecture rules for `Alias.Crm.Host` references and forbidden external packages such as Sage SDKs in Core/CRM) → when adapters arrive.

### 2026-11-27 — M1 T01 scaffold (day 1) — branch `m1/01-scaffold` — `devops` agent
- Completed (brief docs/milestones/M1-tasks/T01-scaffold.md): `global.json`, `.node-version`, root `package.json` (`packageManager` pnpm@12.8.1, `engines`); `AliasBusinessSuite.slnx` with the ADR-0002 projects; `Directory.Build.props`, `Directory.Packages.props`, `nuget.config`, NuGet lock files; `Alias.Crm.Host` with anonymous `GET /health/live`; unit/architecture/integration tests; pnpm workspace (`web/apps/crm`, `web/packages/{ui,i18n,api-client}`) with ESLint, Prettier, Vitest; `scripts/ci.ps1` + `scripts/ci.sh`; `.semgrep/alias.yml` (+ rule tests), `trivy.yaml` licence policy; `.github/workflows/ci.yml`, `.github/dependabot.yml`; `.editorconfig`; docs/runbooks/DEV-SETUP.md; docs/DEPENDENCIES.md §7. No domain logic, auth, database or migrations.
- Actual results (committed state, 2026-11-27): `bash scripts/ci.sh` → **CI RESULT: PASS (17 gates)**; `pwsh scripts/ci.ps1` → **CI RESULT: PASS (17 gates)**. dotnet build 0 warnings; dotnet test 16/16; Vitest 10/10 (4 packages); gitleaks 7 commits + 172 files, no leaks; semgrep rule tests 3/3, scan 141 rules / 169 files, 0 findings; Trivy 0 HIGH/CRITICAL (1 MEDIUM, see below), licences 0 UNKNOWN/HIGH/CRITICAL; SBOM CycloneDX 1.7, 314 components. Negative checks run: forbidden `Alias.Crm → Alias.Connect.Mock` reference fails the architecture test; planted fake token fails gitleaks; GPL-3.0/SSPL-1.0 fail the licence gate; failing semgrep rule test exits 1. Host started with `dotnet run` → `/health/live` 200 "Healthy".
- Known issues (superseded by the review-fix entry above): minimatch → **EX-03**; Semgrep registry packs → **EX-02**; Trivy DB fetched at run time; optional platform npm binaries not installed on the scanning OS have no licence data in Trivy; GitHub workflow not yet run.
- Decisions needing approval at the time: **EX-01** (approved since, D-16). Deviations from the brief: `.node-version` exact 24.14.0 and runner `ubuntu-24.04` (no floating versions); eslint 10.14.0 (10.15.0 inside the 14-day window).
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
