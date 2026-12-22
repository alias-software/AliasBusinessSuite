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
| Dependency + license | Trivy fs scan (vulns ≥ High fail), license allow-list (MIT, MIT-0 (D-23), Apache-2.0, BSD, ISC, PostgreSQL, OFL, MPL-2.0 dev-only) | M1 d1 |
| Container scan | Trivy image scan of the host image | M1 d9 |

Rules: tool versions and images pinned; no `continue-on-error` on mandatory gates; no blanket suppressions. Each suppression is inline, justified, and listed in §5.

Licence rule MIT-0 (owner decision D-23, 2026-11-29): MIT-0 is allowed for **test-only** dependencies (development and test tooling that never reaches a shipped artefact), subject to the normal dependency review. Any MIT-0 package that reaches a shipped artefact (bundled into an app, installed on a customer server) needs its own row in docs/DEPENDENCIES.md and its own approval. `trivy.yaml` lists MIT-0 as `unencumbered`; this scope rule is enforced by review (Trivy does not distinguish dev from shipped packages).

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

**Dates are authoritative in [docs/exceptions.json](exceptions.json)** (approved, approver, expires, next review, and an automatic "still present" check). The CI gate "exception expiry" (`scripts/check-exceptions.mjs`) fails when today (UTC) is after an exception's expiry date while the issue is still present, warns within 14 days of an expiry or review date, and fails if this table and the JSON disagree: approved ids (one row per id, no duplicate id in the JSON) and expiry dates (the Expiry column must state exactly the JSON `expires` date: first in the cell, no other date; `none`/`standing` when the JSON has no expiry). Change both together in the same PR.

**Accepted Trivy findings:** an exception may accept specific HIGH/CRITICAL Trivy findings through `trivyIgnore` in docs/exceptions.json — exact vulnerability id **and** exact versioned package URL, temporary exceptions only, **development dependencies only** (the package must be `"Dev": true` in the same result of the Trivy report). The HIGH,CRITICAL step of the gate "trivy vulnerabilities" (`node scripts/check-exceptions.mjs --trivy-gate artifacts/trivy-vuln.json`) fails on every other HIGH/CRITICAL finding; on a declared pair whose package is no longer (or not provably) a development dependency; on all of them once the exception has expired, has no row here or its Expiry column differs from the JSON; on any validation error of docs/exceptions.json or this table (it does not rely on the separate "exception expiry" gate); and on a malformed report (not SchemaVersion 2, non-array `Vulnerabilities`, unknown severity). There is **no Trivy ignore file**: Trivy always reports every finding (full table, JSON report and SBOM unfiltered). The same script fails on common or accidental ignore mechanisms (any `.trivyignore*` or `.rego` file, `trivy.yaml` content outside the licence allow-list, ignore/filter options or extra `TRIVY_*` settings in the CI scripts and workflows, package/severity-source/DB options such as `--pkg-types`, `--pkg-relationships`, `--vuln-severity-source`, `--db-repository`, `--skip-db-update`, `--offline-scan`, any `--config` other than `/src/trivy.yaml`, Trivy's short options `-c` (`--config`) and `-s` (`--severity`) on a Trivy command or in a Trivy option array (also with a value attached or in a cluster such as `-qs`) and quoted anywhere in those files, so only the checked long forms can set them, and a vulnerability scan without `--include-dev-deps` and `--config /src/trivy.yaml`); a deliberate edit of the CI scripts can bypass any in-script check, so changes to gate files rely on the gate-configuration file review in the CI job summary and on the owner's merge. Self-test: `node scripts/check-exceptions.test.mjs` (run by the "exception expiry" gate).

| Id | Gate | Scope | Reason | Approver | Expiry |
|---|---|---|---|---|---|
| EX-01 (approved 2026-11-27, Control Room D-16) | .NET build — analyzer CA1716 (warnings as errors) | `.editorconfig`: `dotnet_code_quality.CA1716.analyzed_symbol_kinds = NamedType, Method, Property, Event, Parameter` — only the **Namespace** symbol kind is excluded; type and member names stay checked (verified with a probe type named `Imports`, which still fails the build) | `Alias` is a Visual Basic keyword, so CA1716 rejects every `Alias.*` namespace, while ADR-0002 (accepted) fixes the `Alias.*` naming; the suite ships no VB-facing API. **Side effect (N-01):** other keywords used as namespace segments (e.g. `Module`, `Shared`, `Error`, `Next`) also go unflagged — reviewers check new namespace names manually | product owner, 2026-11-27 | none |
| EX-02 (approved 2026-11-27, Control Room D-18 — standing exception) | SAST — Semgrep public registry packs | `p/csharp`, `p/typescript`, `p/react`, `p/secrets` are fetched from the Semgrep registry at run time and are **not version-pinned** (Semgrep CE offers no pack pinning; vendoring rejected) | Conditions, implemented in `scripts/semgrep-registry.py` (called by both CI scripts, gate "semgrep scan (registry packs)"): (1) Semgrep engine pinned by version + digest (`scripts/tool-images.env`); ALIAS rules in-repo (`.semgrep/alias.yml`, rule tests, separate run); **both** the registry and the ALIAS runs use `--disable-nosem`, so `nosemgrep` comments cannot silence any rule. (2) Each run writes `artifacts/semgrep-rules.json` (uploaded with the CI artifact) with the packs, scan date (UTC), Semgrep version, loaded rule count, every loaded rule ID with the SHA-256 of its canonical rule body, SHA-256 of the sorted rule-ID list, SHA-256 per resolved pack config, and the IDs Semgrep executed (`--time`); a summary goes to the log and `$GITHUB_STEP_SUMMARY`. (3) Baseline `.semgrep/registry-baseline.txt` (`<rule-id> <sha256>`, 148 rules on 2026-11-27): a baseline rule missing from the packs **fails** the gate (review + baseline update in a PR, visible in the gate-file summary); new and modified rules are reported. (4) A pack that cannot be downloaded or is empty, an executed rule missing from the hashed set, any scan error (`--strict`) or any finding (`--error`) **fails** the gate. **Limitation:** Semgrep does not expose the content or hashes of the rules it loaded; IDs come from Semgrep itself (`--time`, executed rules only — rules for languages without target files are loaded but not run), while rule bodies/hashes come from a second request to the same registry URL in the same container seconds earlier. A change between the two requests is detected only if it adds an executed rule ID. | product owner, 2026-11-27 | standing; quarterly review from **2027-03-31**; reconsider if reproducible version-pinned public packs become available |

**Closed exceptions** (ids are not reused): **EX-04** (approved 2026-12-02, Control Room D-27, amended 2026-12-05 and 2026-12-06 / D-29; `cross-spawn` 7.0.6, CVE-2026-137199 Critical, CVE-2026-137198 High, CVE-2026-137197 High, ESLint development tooling only; expiry 2026-12-14) — **closed 2026-12-18** by the upgrade to cross-spawn **7.1.2** (lockfile-only, normal resolution within eslint's `^7.0.6`, no override). It expired on 2026-12-14 before the upgrade PR existed, so the Trivy gate failed on every branch from 2026-12-15 until that PR. Details: docs/DEPENDENCIES.md §7.5. **EX-03** (approved 2026-11-27, Control Room D-17, temporary acceptance; `minimatch` 10.2.6, CVE-2026-118764 Medium, ESLint development tooling only; expiry 2026-12-31) — **closed 2026-12-22**, before its expiry, by the upgrade to eslint **10.16.0** + typescript-eslint **8.74.0**, whose own ranges (`^11.0.5`, `^11.0.1`) resolve minimatch **11.0.11** (no override, no `pnpm.overrides`, `minimumReleaseAge` unchanged). The second MEDIUM on 10.2.6, CVE-2026-140006 (fixed in 11.0.8), is resolved by the same upgrade. Details: docs/DEPENDENCIES.md §7.5.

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
| PP-14 | **CLI/MCP credentials security:** OAuth authorization server (PKCE loopback, device code, rotating refresh tokens with reuse detection) and personal access tokens implemented per ADR-0013 §4; least-privilege scopes; maximum lifetimes access 10 min, refresh 30 days (12 h with admin scopes), PAT 90 days (30 days with admin scopes), shorter values configurable by administrators; tokens bound to a named user, deployment and explicit company set, **audience-bound to the intended product deployment** and **never forwarded** to another product or external service; permissions revalidated server-side on every request; revoked immediately on password change, user disable, membership removal and admin revocation; PATs user-bound (no shared accounts, no tenant-wide unrestricted keys), hashed at rest, mandatory expiry, admin-scope MFA re-authentication; client tokens only in the OS credential store (no plaintext fallback) and never in arguments, shell history, config files, logs, traces, error messages or diagnostics; antiforgery kept for cookie writes and cookie+bearer requests rejected; MCP clients pre-registered by administrators only (dynamic registration disabled), with per-client and per-user approve/restrict/disable/revoke; signed CLI release artefacts, plugins verified against trusted signing keys or a signed manifest (adjacent checksum insufficient) and loaded only from administrator-restricted directories; **independent security review** of the authorization server and CLI/MCP clients and **actual automated verification** (authorization, lifetime, audience, revocation, CSRF, plugin-integrity and secret-leak tests) | ADR-0013 §2, §4, §8; D-24; **approved by owner decision D-25, 2026-11-30** | mandatory before any customer uses the CLI or MCP against a deployment with real customer data (and before any on-prem MCP internet exposure, ADR-0013 §8) |
| PP-15 | **Infrastructure command authorization:** provisioning, migration, backup/restore and key-rotation commands run only locally on the product server; OS-level privilege plus explicit per-command operator authorization; `--confirm <deployment-id>` (also non-interactive) required for destructive commands as an **accident-prevention mechanism, not a substitute for authorization**; secrets only from environment, secret store or stdin; no business data or credentials in output, logs, errors or diagnostics; backups encrypted; restore refuses another product, deployment or incompatible version; every run audited (operator log + product audit trail); **never exposed through HTTP or MCP**; **independent security review** and **actual automated verification** on Windows and Linux | ADR-0013 §3; D-24; **approved by owner decision D-25, 2026-11-30**; complements PP-04 and PP-13 | mandatory before production deployment or real customer data |
