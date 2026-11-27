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
_None approved._ Format: id, gate, scope, reason, approver, expiry.

Proposed (awaiting product-owner approval; listed so the merge decision is explicit):

| Id | Gate | Scope | Reason | Approver | Expiry |
|---|---|---|---|---|---|
| EX-01 (proposed 2026-11-27, T01) | .NET build — analyzer CA1716 (warnings as errors) | `.editorconfig`: `dotnet_code_quality.CA1716.analyzed_symbol_kinds = NamedType, Method, Property, Event, Parameter` — only the **Namespace** symbol kind is excluded; type and member names stay checked (verified with a probe type named `Imports`, which still fails the build) | `Alias` is a Visual Basic keyword, so CA1716 rejects every `Alias.*` namespace, while ADR-0002 (accepted) fixes the `Alias.*` naming; the suite ships no VB-facing API | pending (owner) | review when a public SDK for third parties is designed |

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
| PP-01 | PostgreSQL row-level security on every company-owned table; isolation tests pass with EF filters disabled | ADR-0004 | before CRM pilot (Feb 2027) |
| PP-02 | TOTP MFA mandatory for administrators and administrative roles | ADR-0005 | before CRM pilot |
| PP-03 | Data Protection key ring encrypted at rest; rotation and key backup/restore tested | ADR-0005 | before CRM pilot |
| PP-04 | Upgrade from previous release, rollback, and per-product backup/restore tests | ADR-0002, QUALITY.md | before CRM pilot |
| PP-05 | Durable job runner with scheduling, retries and dead-letter queue for Connect | ADR-0007 | January 2027 (job-runner ADR) |
| PP-06 | Audit retention, purge job and data-subject anonymisation | ADR-0006, D-12 | with legal review |
| PP-07 | Breached/common password check (dataset licence reviewed) | ADR-0005 | before CRM pilot |
| PP-08 | Legal review: Law 09-08/CNDP, DPA, licences, SBOM, attribution | D-12 | 31 Jan 2027 |
| PP-09 | Independent (non-AI) security review and authorized OWASP ZAP scan on staging | SECURITY.md | before commercial launch |
| PP-10 | Signed licence verification (ADR-0010) | COMMERCIAL.md | before commercial launch |
