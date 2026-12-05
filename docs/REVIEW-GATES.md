# Review and CI gates (proposal)

Applies to every branch merged into `main`. One script, `scripts/ci.ps1` (and `scripts/ci.sh`), runs the same deterministic gates locally and in CI so agents and CI produce comparable evidence.

## 1. Deterministic gates (mandatory; a failure or NOT RUN blocks merge)

| Gate | Command (planned) | Introduced |
|---|---|---|
| Restore with lockfiles | `dotnet restore --locked-mode`, `pnpm install --frozen-lockfile` | M1 d1 |
| Format | `dotnet format --verify-no-changes`, `pnpm prettier --check` | M1 d1 |
| Lint / typecheck | `pnpm lint`, `pnpm typecheck` (TS strict), .NET analyzers with warnings as errors | M1 d1 |
| Build | `dotnet build -c Release`, `pnpm build` | M1 d1 |
| Unit tests | `dotnet test` (unit projects), `pnpm test` (Vitest) | M1 d1 |
| Integration tests | `dotnet test tests/*IntegrationTests` — real PostgreSQL via Testcontainers | M1 d2 |
| Architecture tests | dependency rules, endpoint-policy, company-filter coverage | M1 d3 |
| Migration test | apply all migrations to empty DB; check no pending model changes | M1 d2 |
| OpenAPI drift | regenerate and diff `openapi/*.json` | M1 d5 |
| i18n completeness | fail on missing fr/en/ar keys | M1 d7 |
| E2E + a11y | Playwright (1440/768/390 × fr/en/ar) + axe (0 serious/critical) | M1 d9 |
| Secret scan | gitleaks (pinned image) on full history | M1 d1 |
| SAST | Semgrep CE (pinned image) with C#/TS/React rule packs + ALIAS custom rules (no raw SQL, no `dangerouslySetInnerHTML`) | M1 d1 |
| Dependency + license | Trivy fs scan (vulns ≥ High fail), license allow-list (MIT, Apache-2.0, BSD, ISC, PostgreSQL, OFL, MPL-2.0 dev-only) | M1 d1 |
| Container scan | Trivy image scan of the host image | M1 d9 |

Rules: tool versions and images pinned; no `continue-on-error` on mandatory gates; no blanket suppressions. Each suppression is inline, justified, and listed in §5.

## 2. AI review gate (mandatory, separate contexts — `review-gate` skill)
1. `code-reviewer` (read-only) → verdict APPROVE / APPROVE WITH NITS / CHANGES REQUIRED.
2. `security-reviewer` (read-only) → findings by severity with file:line, evidence, remediation.
3. `qa` → acceptance-test coverage map + actual run results.
4. `performance` when queries, list endpoints, connectors or bundle size change.
The implementing agent fixes; the same reviewer type re-reviews fixed findings. Findings and outcomes go to STATUS.md.

## 3. Human gates
- Product owner approves: ADRs, milestone scope, design packs, representative screens, merges to `main` (until branch protection with CI exists, merge is manual by the human), releases, any production access, new paid dependencies, exceptions.
- Before commercial launch: independent (non-AI) security review and authorized OWASP ZAP scan on staging; legal review (Law 09-08 / CNDP, licenses).

## 4. Blocking rules
- Any open Critical/High security finding, failed or NOT RUN mandatory gate, or CHANGES REQUIRED verdict blocks merge.
- Medium/Low: may merge only with an entry in STATUS.md "Known issues" and an owner/date.
- Release additionally requires the QUALITY.md release checklist (install, upgrade, rollback, backup/restore, signed licence, audit, monitoring, docs, runbook, pricing, pilot feedback).

## 5. Approved exceptions
Format: id, gate, scope, reason, approver, expiry.

**Dates are authoritative in [docs/exceptions.json](exceptions.json)** (approved, approver, expires, next review, and an automatic "still present" check). The CI gate "exception expiry" (`scripts/check-exceptions.mjs`) fails when today (UTC) is after an exception's expiry date while the issue is still present, warns within 14 days of an expiry or review date, and fails if this table and the JSON disagree (approved ids, expiry dates). Change both together in the same PR.

| Id | Gate | Scope | Reason | Approver | Expiry |
|---|---|---|---|---|---|
| EX-01 (approved 2026-11-27, Control Room D-16) | .NET build — analyzer CA1716 (warnings as errors) | `.editorconfig`: `dotnet_code_quality.CA1716.analyzed_symbol_kinds = NamedType, Method, Property, Event, Parameter` — only the **Namespace** symbol kind is excluded; type and member names stay checked (verified with a probe type named `Imports`, which still fails the build) | `Alias` is a Visual Basic keyword, so CA1716 rejects every `Alias.*` namespace, while ADR-0002 (accepted) fixes the `Alias.*` naming; the suite ships no VB-facing API. **Side effect (N-01):** other keywords used as namespace segments (e.g. `Module`, `Shared`, `Error`, `Next`) also go unflagged — reviewers check new namespace names manually | product owner, 2026-11-27 | none |
| EX-03 (approved 2026-11-27, Control Room D-17 — temporary acceptance) | Dependency vulnerabilities (below the HIGH/CRITICAL threshold) | `minimatch` 10.2.6, CVE-2026-118764 (DoS via crafted glob pattern expansion), severity **Medium** (subject to continued verification); scope: **ESLint development tooling only** (via `eslint` 10.14.0, which requires `^10.2.6`). Target: minimatch **11.0.1 or later** | Owner: **security-reviewer** agent; remediation: **devops** agent. Conditions: (1) the vulnerable package is absent from production artefacts — verified 2026-11-27, evidence in STATUS.md; (2) ESLint processes no untrusted glob patterns in our configuration — verified 2026-11-27, evidence in STATUS.md; (3) monitor ESLint releases and Dependabot alerts; (4) reassess at every security review gate; (5) apply the compatible update as soon as available; (6) no incompatible forced override (no `pnpm.overrides`); (7) no global suppression and no weakening of the Trivy gate — it still fails on HIGH/CRITICAL, minimatch is not in `.trivyignore.yaml` (whose only entries are EX-04's two cross-spawn 7.0.6 CVEs, applied to the HIGH,CRITICAL step only) and the MEDIUM stays visible in the report (a second MEDIUM on the same version, CVE-2026-140006, fixed in 11.0.8, is also visible; docs/DEPENDENCIES.md §7.5); (8) reopen immediately if severity or exposure increases | product owner, 2026-11-27 | **2026-12-31 — no automatic extension** |
| EX-04 (approved 2026-12-02, Control Room D-27 — temporary exception; amended 2026-12-05 to add CVE-2026-137198) | Dependency vulnerabilities — Trivy HIGH/CRITICAL gate | `cross-spawn` **7.0.6**: **CVE-2026-137199** (command injection on Windows when spawning batch files), severity **Critical**, and — added by the owner's amendment of D-27 on 2026-12-05, same conditions and expiry — **CVE-2026-137198** (argument injection on Windows via backslashes before a double quote), severity **High**; scope: **ESLint development tooling only** (via `eslint` 10.14.0, which requires `^7.0.6`). Fixed version 7.1.0 (published 2026-11-28) is blocked by the two-week `minimumReleaseAge` (pnpm-workspace.yaml) until 2026-12-12. **Mechanism:** two entries in `.trivyignore.yaml`, one per CVE (purl `pkg:npm/cross-spawn@7.0.6` exactly, `expired_at: 2026-12-12T23:59:59Z`, statement naming EX-04; the CVE-2026-137198 statement also says "D-27 amended 2026-12-05"), read **only** by the HIGH,CRITICAL step of the gate "trivy vulnerabilities" (`trivy convert --ignorefile=/ignore/trivyignore.yaml --show-suppressed`, single read-only file mount); the full information table, both fs scans and the SBOM run with `--ignorefile=` (ignore files disabled), so both CVEs stay visible. Trivy stops applying an entry at `expired_at` (a date without time = 00:00 UTC of that day, verified 2026-12-05 with the pinned Trivy 0.76.2), so 23:59:59Z keeps it valid through the expiry day like docs/exceptions.json. **Guard** (`scripts/check-exceptions.mjs`, in the gate "exception expiry" and again with `--trivy-ignore` by the gate step right before it applies the file): fails on any entry not declared in the `trivyIgnore` of an approved, unexpired, temporary exception, on a purl that is not the declared exact version, on a missing `expired_at` or one later than the end of the exception's expiry day, on any layout other than id/purls/expired_at/statement, and on any other ignore mechanism (another `.trivyignore*` file, a `.rego` policy, ignore/VEX keys in `trivy.yaml`, other ignore flags or `TRIVY_IGNORE*`/`TRIVY_VEX` variables in the CI scripts or workflows) | Owner: **security-reviewer** agent; remediation: **devops** agent. Conditions: (1) development tooling only, absent from production artefacts — verified 2026-12-05: `pnpm why cross-spawn -r` shows the single version 7.0.6 reached only through `eslint` 10.14.0 (devDependencies of the root and the four web packages, and ESLint plugins' peer edges); `pnpm --filter @alias/crm list --prod --depth Infinity` → react, react-dom, scheduler (+ workspace i18n) only; 0 `cross-spawn` hits in `web/apps/crm/dist` and the `web/packages/*/dist` outputs (including the source map), in `src/crm/Alias.Crm.Host/bin/Release` and in `dotnet publish src/crm/Alias.Crm.Host -c Release` (32 files, no `.js`, no `node_modules`); (2) ESLint passes no untrusted arguments — its only call sites are `lib/cli.js:269` (`npx @eslint/config-inspector@latest` + flags from the developer's own `--config`, only with `--inspect-config`) and `lib/shared/runtime-info.js:53` (`npm`/`node` version queries, only with `--env-info`); our scripts run only the fixed command `eslint . --max-warnings 0`, which uses neither (lead verification 2026-12-02, re-checked 2026-12-05); (3) monitor cross-spawn/ESLint releases and Dependabot alerts; (4) upgrade to cross-spawn **7.1.0** through the normal lockfile update on **2026-12-12** and delete the ignore entry and this exception; (5) no `pnpm.overrides` / forced resolution; (6) only CVE-2026-137199 and CVE-2026-137198 on cross-spawn 7.0.6 are ignored — the gate still fails on every other HIGH/CRITICAL finding, including any other CVE on the same package; (7) reopen immediately if exposure increases (e.g. cross-spawn reaches a runtime dependency or a script passes untrusted arguments to ESLint) | product owner, 2026-12-02; amended 2026-12-05 (CVE-2026-137198) | **2026-12-12 — no automatic extension** |
| EX-02 (approved 2026-11-27, Control Room D-18 — standing exception) | SAST — Semgrep public registry packs | `p/csharp`, `p/typescript`, `p/react`, `p/secrets` are fetched from the Semgrep registry at run time and are **not version-pinned** (Semgrep CE offers no pack pinning; vendoring rejected) | Conditions, implemented in `scripts/semgrep-registry.py` (called by both CI scripts, gate "semgrep scan (registry packs)"): (1) Semgrep engine pinned by version + digest (`scripts/tool-images.env`); ALIAS rules in-repo (`.semgrep/alias.yml`, rule tests, separate run); **both** the registry and the ALIAS runs use `--disable-nosem`, so `nosemgrep` comments cannot silence any rule. (2) Each run writes `artifacts/semgrep-rules.json` (uploaded with the CI artifact) with the packs, scan date (UTC), Semgrep version, loaded rule count, every loaded rule ID with the SHA-256 of its canonical rule body, SHA-256 of the sorted rule-ID list, SHA-256 per resolved pack config, and the IDs Semgrep executed (`--time`); a summary goes to the log and `$GITHUB_STEP_SUMMARY`. (3) Baseline `.semgrep/registry-baseline.txt` (`<rule-id> <sha256>`, 148 rules on 2026-11-27): a baseline rule missing from the packs **fails** the gate (review + baseline update in a PR, visible in the gate-file summary); new and modified rules are reported. (4) A pack that cannot be downloaded or is empty, an executed rule missing from the hashed set, any scan error (`--strict`) or any finding (`--error`) **fails** the gate. **Limitation:** Semgrep does not expose the content or hashes of the rules it loaded; IDs come from Semgrep itself (`--time`, executed rules only — rules for languages without target files are loaded but not run), while rule bodies/hashes come from a second request to the same registry URL in the same container seconds earlier. A change between the two requests is detected only if it adds an executed rule ID. | product owner, 2026-11-27 | standing; quarterly review from **2027-03-31**; reconsider if reproducible version-pinned public packs become available |

## 6. Branching and GitHub (D-08 approved 2026-11-25)
- Host: **GitHub private repository `AliasBusinessSuite`**, preferably owned by the ALIAS GitHub organization; GitHub Actions for CI.
- `main` protected: pull request required, all mandatory CI checks required, force pushes and branch deletion blocked, linear history; **final merge approval stays with the product owner** (no auto-merge; Claude never merges).
- If the GitHub plan does not support branch protection on private repositories, keep manual merge control by the owner until an upgrade is approved (no paid plan without approval).
- Actions pinned by full commit SHA; workflow `permissions:` least privilege (default `contents: read`); Dependabot for NuGet, npm and GitHub Actions; Actions minutes monitored to avoid unexpected cost.
- Never push credentials, licence private keys or customer data. No push until the owner has authenticated and the repository exists.

### Actual GitHub configuration (2026-11-25)
| Setting | State |
|---|---|
| Repository | https://github.com/alias-software/AliasBusinessSuite — **private**, organization `alias-software` (GitHub **Free** plan), default branch `main` |
| Merge methods | squash only; merge commits and rebase merges disabled; auto-merge disabled; head branches deleted after merge; wiki/projects off |
| Dependabot | vulnerability alerts **on**; security update PRs **on**; version updates (`.github/dependabot.yml`) added with the CI workflow on M1 day 1 |
| Actions | enabled; `GITHUB_TOKEN` default **read-only**, cannot approve PRs; **full-SHA pinning required** by repository policy |
| Branch protection / rulesets | **Not available** on GitHub Free for private repositories (API: "Upgrade to GitHub Pro or make this repository public"). Fallback per D-08: **manual merge control** — all changes via PR; only the product owner merges; Claude agents are **denied** `gh pr merge` and merge API calls by `guard-commands.mjs`, and every push and every GitHub settings change requires the owner's confirmation. Upgrade to GitHub Team only with owner approval. |
| Secret scanning / push protection | Not available for private repos without GitHub Advanced Security (paid). Covered by gitleaks (local hook + CI gate). |
| Authentication | owner's `gh` login (account GlitchMyWay, scopes gist, read:org, repo, workflow); git uses `gh auth git-credential` configured **in this repository's local git config only** |
- Work branches: `m1/<task-id>-<slug>`; parallel work in `git worktree`s under `../AliasBusinessSuite.worktrees/`; max 2 concurrent build-heavy worktrees on this machine.
- Migrations: only the `database` agent's branch adds migrations in a milestone; others rebase onto it.

## 7. Pre-production gate register (mandatory before any real customer data or deployment)
Deferred from M1 by the owner (D-01/D-02, 2026-11-25). None may be waived without a documented owner exception in §5.

| ID | Gate | Source | Target |
|---|---|---|---|
| PP-01 | PostgreSQL row-level security on every company-owned table, **including audit records**; company isolation enforced at the database level from a **non-spoofable company security context**; isolation tests pass with EF filters disabled; verified that a compromised application database role cannot access another company's audit records; automated negative security tests required | ADR-0004; extended by owner decision D-21, 2026-11-29 (T02 finding S-03) | before CRM pilot (Feb 2027) |
| PP-02 | TOTP MFA mandatory for administrators and administrative roles | ADR-0005 | before CRM pilot |
| PP-03 | Data Protection key ring encrypted at rest; rotation and key backup/restore tested | ADR-0005 | before CRM pilot |
| PP-04 | Upgrade from previous release, rollback, and per-product backup/restore tests | ADR-0002, QUALITY.md | before CRM pilot |
| PP-05 | Durable job runner with scheduling, retries and dead-letter queue for Connect | ADR-0007 | January 2027 (job-runner ADR) |
| PP-06 | Audit retention, purge job and data-subject anonymisation | ADR-0006, D-12 | with legal review |
| PP-07 | Breached/common password check (dataset licence reviewed) | ADR-0005 | before CRM pilot |
| PP-08 | Legal review: Law 09-08/CNDP, DPA, licences, SBOM, attribution | D-12 | 31 Jan 2027 |
| PP-09 | Independent (non-AI) security review and authorized OWASP ZAP scan on staging | SECURITY.md | before commercial launch |
| PP-10 | Signed licence verification (ADR-0010) | COMMERCIAL.md | before commercial launch |
| PP-11 | No customer data reaches external AI assistants through MCP until the legal review (D-12) and the ADR-0012 security requirements are met (independent security review, authorization tests) | ADR-0012, D-19 | before any customer enables MCP |
| PP-12 | **Audit integrity:** audit table ownership separated from the business database migration role; unauthorized audit modification, deletion and trigger disabling prevented; tamper detection by hash chaining or independently protected audit storage; server-side logging of audit schema DDL operations; audit integrity verified by automated tests | Owner decision D-21, 2026-11-29 (T02 finding S-04) | before production deployment or real customer data |
| PP-13 | **Secure database provisioning:** sensitive statement and parameter logging disabled during database role provisioning; `pg_stat_statements` and `auto_explain` configurations verified not to expose credential material; database server logs protected by restricted access and secure retention; credential rotation required if sensitive provisioning logs are exposed; provisioning procedure documented and tested | Owner decision D-21, 2026-11-29 (T02 finding S-08) | before production deployment or real customer data |
