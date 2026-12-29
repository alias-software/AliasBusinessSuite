# Status history

Moved from [STATUS.md](../../STATUS.md) on 2026-12-29. Everything here is older and kept unchanged, apart from link paths. It may be out of date; STATUS.md wins. The entry "2026-12-22 evening" also holds the notes of 23 to 29 December, not in strict date order.

## State of 2026-12-06 (superseded): evening, M1 day 6 of 10; T03, T06a and T07b/T08 running in parallel
- **M1** started 27 Nov. Target is Fri 11 Dec; under the D-15 contingency it can run to Tue 15 Dec at the latest. Repo: https://github.com/alias-software/AliasBusinessSuite (private). The owner merges every PR; agents cannot merge (enforced by a hook).
- **Merged to `main`:**

  | Item | PR | Commit |
  |---|---|---|
  | T01 scaffold and 19 CI gates | #2 | 1cd28dd |
  | T02 database | #5 | c142f65 |
  | D-20/D-21 | #6 | a1bdf58 |
  | Mvc.Testing bump | #4 | ff074fc |
  | EX-04 exact-pair Trivy exception gate (D-27, D-29) | #9 | 39b0e5f |
  | ADR-0013 accepted, `aliasctl` renames, D-28, usage guard 85% | #8 | 61c0115 |
  | **T07a web foundation (Médina, i18n fr/en/ar, a11y)** | #10 | 212da51 |

- **In progress.** Each task has its own worktree under `.claude/worktrees/`, branched from 212da51, and its brief in `docs/milestones/M1-tasks/`:

  | Task | Branch | Agents | Covers |
  |---|---|---|---|
  | **T03** auth, sessions, company context, policies, mandatory host-startup assertions | `m1/03-auth` | `qa` writes the acceptance tests first, then `backend` | AT-M1-01, 02, 09, 17, 21 and the startup part of 18 |
  | **T06a** Connect runtime core and mock adapter | `m1/06-connect` | `integration` | AT-M1-11/19 at library level; the HTTP endpoints are T06b, after T03 |
  | **T07b/T08** API client, login, company switcher, accounts screens | `m1/08-accounts-ui` | `frontend-ui` | written against the §4 contract with dev/test mocks; AT-M1-13 Vitest part |

- **Remaining after these:**
  - T04: audit service, audit API, SaveChanges guard (AT-08, 16, 18).
  - T05: CRM accounts API, idempotency, OpenAPI drift check (AT-03…07, 10, 20), then **review gate #1**.
  - T06b: Connect HTTP endpoints.
  - T09: Playwright suites, compose demo (AT-12/13).
  - T10: **review gate #2**, demo.
  - **Schedule risk:** four working days remain for this list. Work runs in parallel where independent. Any slip is recorded here with its cause; the hard stop is 15 Dec.
- **Security exceptions:**
  - EX-04 covers cross-spawn 7.0.6 (CVE-2026-137199/137198/137197) until **2026-12-14**. **Sun 13 Dec after 03:57 UTC:** open the cross-spawn 7.1.2 PR that removes EX-04, and include security follow-up L-A (reject the short Trivy `-c`/`-s` flags).
  - EX-03 covers minimatch (Medium, dev-only) until 2026-12-31.
- **Open PR:** Dependabot #7 (eslint and a TypeScript major), CI failing, not merged; revisit after T08.
- **Follow-ups:**
  - R3-3, R5-01/02/03, N-a, N-b (T02 provisioner).
  - S2 CSP nonce, S5, S6, devops D1/D2 (T07a).
  - PP-16 signed release artefacts (D-28): the architect registers it.
- **Usage guard (owner 2026-12-05):** estimate-based thresholds warn at 75% and pause at 85%; exact data warns at 80% and pauses at 90%. Handover git commands are allowed while paused.
- **Autonomy (owner 2026-12-06):**
  - Claude pushes, opens PRs and makes routine decisions without asking, recording each decision here and in the Control Room.
  - These still need the owner: merges, production access, real customer data, ERP writes, purchases, and **accepting new security findings** (D-29 precedent).
- **Control Room:** https://claude.ai/artifact/V1FjeP84Fam9eNGax2tcA2. Read `items`, `meta/go` and `messages` at session start.
- **Open decisions:** D-05 (ERP versions and sandbox, partly open), D-07 (hosting region, after legal review), D-11 (AI/PB repos, partly open).

## Where things are
| What | File |
|---|---|
| Owner decisions (durable record) | [docs/decisions/2026-11-25-owner-decisions.md](../decisions/2026-11-25-owner-decisions.md) |
| ADRs (0001–0009 Accepted; 0010–0011 Proposed) | [docs/adr/README.md](../adr/README.md) |
| M1 plan + acceptance tests | [docs/milestones/M1-crm-vertical-slice.md](../milestones/M1-crm-vertical-slice.md) |
| Review/CI gates + **pre-production gate register (PP-01…13)** | [docs/REVIEW-GATES.md](../REVIEW-GATES.md) |
| Threat model M1 | [docs/threat-models/M1-core-connect-crm.md](../threat-models/M1-core-connect-crm.md) |
| Dependency/license inventory | [docs/DEPENDENCIES.md](../DEPENDENCIES.md) |
| Claude agents/skills/hooks/plugins (installed versions) | [docs/CLAUDE-TOOLING.md](../CLAUDE-TOOLING.md) |
| Environment + Docker verification | [docs/analysis/ENVIRONMENT.md](../analysis/ENVIRONMENT.md) |
| CRM V1 inputs (pilots, perf baseline) | [docs/product/CRM-V1-INPUTS.md](../product/CRM-V1-INPUTS.md) |
| ERP targets | [docs/product/CONNECT-ERP-TARGETS.md](../product/CONNECT-ERP-TARGETS.md) |
| Compliance plan (legal review by 31 Jan 2027) | [docs/compliance/COMPLIANCE-PLAN.md](../compliance/COMPLIANCE-PLAN.md) |
| Design brief | [docs/design/DESIGN-BRIEF.md](../design/DESIGN-BRIEF.md) |
| Gap analysis (original) | [docs/analysis/GAP-ANALYSIS.md](../analysis/GAP-ANALYSIS.md) |

## Open decisions
- **D-33 (owner, 2026-12-18):** M1 missed its 15 Dec hard stop. Cause: review rounds took longer than planned (T03, T06a and T08 each needed 1–2 fix rounds), and there were usage and owner pauses. **Full scope kept. New target Fri 8 Jan 2027, hard stop Fri 15 Jan 2027.**
- **2026-12-18:** EX-04 expired on 14 Dec, so the Trivy gate fails on every branch. devops is opening the cross-spawn 7.1.2 PR that removes EX-04, plus L-A. The repository is still public, past the owner's own 14–16 Dec deadline; the owner has been reminded.
- **D-30 (owner, 2026-12-08):** ADR-0014 accepted, together with the pre-production gate "no mock adapter assembly in production artefacts". ERP adapters are named `Alias.Connect.Adapters.*`, and the host is the composition root. The mock is allowed only in Development, Test and Demo; anywhere else the host refuses to start.
- **D-31 (owner, 2026-12-08, interim until legal review D-12):** email and phone are masked in audit before/after values; other fields stay in clear. Stored client IPs are truncated to /24 for IPv4 and /48 for IPv6.
- **D-32 (owner, 2026-12-08, M1 only):**
  - (a) Memberships skip the per-company read query filter (ADR-0004 §3). Full coverage comes with PP-01 row-level security.
  - (b) TypeScript client generation (ADR-0008) is deferred to M2. In M1, a contract test checks the web client against the OpenAPI document.
- D-05 partially open: Sage X3 V12 patch level + API licensing, Sage 100 versions + Objets Métiers licensing, sandbox access (needed before January connector work).
- D-07 open: cloud region (after legal review D-12).
- D-11 partially open: Alias AI / PB repository locations (before the May review).
- Weekly capacity review (D-06): one human owner, 15–20 h/week.

## Handovers (newest first)

### 2026-12-22 evening — resumed with full owner permission
- **PR #19 opened** (`ci/minimatch-eslint` → base `ci/cross-spawn-7.1.2`, stacked on #15): eslint 10.16.0 + typescript-eslint 8.74.0 resolve minimatch 11.0.11; EX-03 closed; no overrides. Local fresh-clone `ci.sh`: restore, build, `dotnet test -c Release` 128/0 PASS, then interrupted during `pnpm install` (session end), so web and scanner gates were not completed locally; GitHub CI on #19 is authoritative.
- **Dispatched:** T06a fix round 3 (integration: S-1, S-2, M-1, S-3 note, L-2, S-4, N-1, N-2); T03 round-3 code re-review and security re-check; T08 round-3 code re-review and QA browser re-check (dev server :5191).
- **Push hook:** after three automated-review passes, `guard-commands.mjs` silently allows only an unquoted `git [-C dir] push [-q|-u|-v] origin <non-main branch>`; every other push form, remote change and sensitive `git config` write asks (ba1f31f; hook self-test 259 passed, 3 pre-existing estimator failures).
- **PR #19 GitHub CI: "deterministic gates" PASS (4m36s, run 51155682916).** Merge order for the owner: #15, then #19 (rebased onto main by then), then #13.
- **D-34 (lead, 2026-12-22): every server wire `messageKey` is dotted snake_case, including field-level keys.** In the T05 PR, rename these 5 wire keys in `serverMessageKeys` (`web/packages/api-client/src/contract.ts`) together with the server side: `validation.minLength`→`validation.min_length`, `validation.maxLength`→`validation.max_length`, `validation.countryCode`→`validation.country_code`, `validation.pageSize`→`validation.page_size`, `crm.accounts.codeDuplicate`→`crm.accounts.code_duplicate`. The client translation keys stay camelCase (`messages.ts` maps wire key to translation key). The fake's inconsistent 409 (T08 L-1) is fixed in the same PR. Why: one canonical rule for the whole contract, as T03 established; the mapping layer keeps the change to wire keys and tests.
- **Docker** was down again after the restart. Both T03 reviewers lost the 212 integration tests to the Docker named pipe. Docker Desktop restarted, engine 29.9.3; the T06a agent was told.
- **T03 round 3 reviews: security APPROVE, code APPROVE** (condition met: **lead run at 2aa5d26 with Docker up, `dotnet test -c Release` 288/0/0**). **T03 is approved.** Its PR opens after #15 merges; locked restore needs the 10.0.16 bump, so the branch is rebased onto main first. All round-2 items (H-1/F1, H-2/F2, L-1/F4, L-2/F3, Nit-1, Nit-2, F5) closed in code. Follow-ups, none blocking, to do in T04 (audit service):
  - R3-1 Low: the startup check does not refuse `has_parameter_privilege('session_replication_role','SET')` or `'ALTER SYSTEM'`. A drifted grant would let the runtime role disable company-id and audit triggers for its session.
  - R3-2 Info: no test for invalid UTF-8 or an unpaired surrogate inside the login JSON.
  - R3-3 Info: the `LoginRequest` record's `ToString()` includes the password; redact it.
  - N-1: replace the `NOT LIKE 'pg\_%'` filter (depends on `standard_conforming_strings`) with `starts_with`.
  - N-2: add an exact 8192/8193 boundary test.
  - Reviewers ran: Release build 0/0; non-integration tests 76/76.
- **T08 round 3 code review: APPROVE WITH NITS.** All seven round-2 items closed. Lead runs: `pnpm run format:check` PASS (blocked for the read-only reviewer). Reviewer runs: lint, typecheck, build (check-dist PASS) all exit 0; tests 624/0.
  - L-1 is covered by D-34.
  - Nits, to fold into the next T08/T09 touch:
    - N-1: retry on antiforgery only for state-changing, non-login requests.
    - N-2: the fake compares company ids with inconsistent case.
    - N-3: `finiteNumber` accepts hex, exponent and negative values.
    - N-4: the fake returns 404 where the framework returns 405.
    - N-5: the T08 handover header is stale.
  - The QA browser re-check is still running.
- **T04 started (lead decision, allowed by the brief):** branch `m1/04-audit`, worktree `.claude/worktrees/m1-04`, created from `origin/m1/03-auth` at 2aa5d26. It is rebased onto main after T03 merges. QA writes the failing acceptance tests and `T04Contract.cs` first; the backend implements after.
  - Item 7 (`IConnectAuditPort`) is out of this round until T06a is on main.
  - T03 follow-ups R3-1, R3-2, R3-3 and N-2 are added as T04 acceptance tests.
  - The brief's package-date line is superseded by the 14-day rule.
  - **Owner questions from the brief, interim rules applied until answered:**
    - (1) personal data in audit `changes`: email and phone stored as `{changed:true}`; name, code, ICE, city, country and source in clear;
    - (2) client IP: IPv4 /24, IPv6 /48, null for `system:connect`; not returned by the API in M1.
- **Owner merged PR #15 (squash, f77d42e, 2026-12-22 20:17 UTC).** Main now has 2 moderate Dependabot alerts (minimatch), which #19 closes.
  - #19 was rebased onto main (7de74c9, 3c6fdcc; force-push with lease).
  - **T03 rebased onto main** (head 2d1ae86): `dotnet restore --locked-mode` OK, Release build 0/0. **PR #20 opened.**
  - **T08 rebased onto main** (head 6c555a7): `pnpm install --frozen-lockfile` OK.
  - Dependabot: #16 (setup-node 7.2.0, published 2026-12-02) rebase requested. #17 (Npgsql EF 10.0.4 2026-11-20, Testcontainers.PostgreSql 4.17.0 2026-11-16, xunit.v3 4.0.4 2026-12-04, all past the 14-day rule) is being rebased by Dependabot. #18 should not be merged: TypeScript 7 and jsdom 31 majors, and it overlaps #19. Recommend closing it after #19 merges.
- **T08 QA browser re-check (Playwright Chromium, fake API): 5 of 6 PASS.**
  - Focus return 9/9. Load: 0 console errors, 0 4xx. axe: 30 runs, 0 serious/critical. Problem-type UI: 72 cases localized. Antiforgery retry: 9/9.
  - **FAIL H1 (High, regression from QA F4 55b7a9d):** at 390 px a multi-company user loses the language switcher and the user menu (sign-out). The header row has `overflow-hidden` (AppShell.tsx:163) and the switcher name is about 162 px.
  - L1: a single-company user's name shows one letter at 390 px.
  - L2: no h1 on the not-found and no-company pages.
  - **T08 fix round 4 dispatched** (H1, L1, L2, review nits N-1…N-5; field keys stay for T05 per D-34).
- **T06a round 3 pushed** (3b85af4..82cde8f). Implementer: format clean, Release build 0/0, full `dotnet test -c Release` **226/0/0**; 8 new integration tests failed against the old code.
  - **Security re-check: APPROVE.** S-1, S-2, S-4 closed; S-3 accepted as a gate; S-5 unchanged. Reviewer's Connect run: 50/0.
  - New gates before the first real adapter:
    - R3-L1 Low: dead-letter growth has no cap. A stalled stream can add about 20k rows per run. Needs a per-run cap on new dead letters or a per-connection pause, plus the dead-letter index and PP-05 retention; the handover wording should give the per-run bound.
    - R3-I1 Info: the redactor misses lowercase percent-encoding, form encoding, Base64url and unpadded Base64.
  - **Code re-review: APPROVE WITH NITS.** Reviewer runs: build 0/0, format clean, `dotnet test -c Release` 226 passed.
    - L-A Low: same as R3-L1; the handover overstated "bounded".
    - L-B Low: name validation counts UTF-16 units while the database counts code points, so one emoji name fails with 23514. With M-1, a page of two or more such names stalls the connection.
    - L-C Low: no test for a single port-caught constraint failure on a multi-record page.
    - Nit: the test database `alias_test_connect_systemic` is never dropped.
  - **T06a rebased onto main** (head 58da5dc, force-pushed). Locked restore fails with NU1004: the `Alias.Connect.Tests` lock file was created with 10.0.15.
  - **Small round 4 dispatched:** lock-file refresh, L-B fix with tests, L-C test, handover wording for L-A/R3-L1/R3-I1 as gates, the nit, and a local `ci.sh` run. Then the PR.
- **Owner merged #13** (LICENSE and SECURITY.md).
  - CI: #16, #17 and #19 green after a re-run. The first failures on #19 and #16, and the first on #20, were all the Semgrep registry gate: the `p/csharp` pack was not fetched (27 rules missing) while the registry was flaky. Every other gate passed.
  - #20 (T03) passed 18 of 19 gates, including `dotnet test` 288/0 on GitHub; re-run requested for the Semgrep gate.
- **T06a round 4 pushed** (58da5dc..2381dd8).
  - 666d4fb: `Alias.Connect.Tests` lock file moved to 10.0.16; locked restore OK.
  - e31df6d: L-B, CRM port lengths counted in code points (3 tests failed first, then passed).
  - 5b1ec16: L-C, a one-record constraint gives a `partial` run; the test fails if the systemic rule is weakened.
  - 2381dd8: handover §10/§11 with the dead-letter-growth correction and gates (HMAC digest or cap before any scheduled trigger; R3-I1 before the first real adapter).
  - Results: format clean, build 0/0, `dotnet test -c Release` **230/0/0**. Local `ci.sh` 6 of 19 not passed, all environmental: Node drift, and gitleaks/trivy×2/sbom cannot run from a worktree; the Semgrep registry did not resolve.
  - **Code review of round 4: APPROVE.** Reviewer runs: locked restore OK, build 0/0, Connect 54/0. **PR #21 opened.**
    - **T05 input (R4-L1):** the accounts API must reuse the code-point length rules. Move the M1 §3 account rules into one `Alias.Crm.Accounts` rule set used by both the port and T05, and add a T05 test with U+20000 cases.
    - R4-N1: no astral boundary tests yet for code and phone.
    - R4-N2: assert `server_encoding = UTF8` in the provisioner or the migration tests and in the deployment docs.
- **T04 QA tests-first done** (7 commits, now 8518d31 after a rebase onto the rebased T03). 372 total: 301 pass (all 288 existing plus 13 guards), 71 new tests fail for the intended reasons; no compile or fixture errors. R3-2 could not be reproduced and is kept as a guard.
  - Lead decisions on QA's 10 open points are in the backend brief: guard before EF's key-change exception; IP formats; ClientIp service-only; the truncation shape; the secret-name net; flood-control details; `validation.page`/`validation.object_id` (D-34 casing); default pageSize per ADR-0008 or 50; redaction unit tests; R3-1, R3-3 and the T03 N-1 `starts_with` fix in T04.
  - **Backend implementation dispatched.**
- **Owner merged #16, #17 and #19.** The lead closed #18 with a note: it held the TypeScript 7 and jsdom 31 majors, and its eslint part landed in #19.
- **Push hook** (e2d7832, 8199eef): a force push is silent only with both `--force-with-lease` and `--force-if-includes`, to an agent branch prefix (m1/, ci/, chore/, fix/, feat/, docs/, test/). Hook self-test: 268 passed, 3 pre-existing failures. The lead pushes in separate plain commands, so the owner gets no prompts.
- **T08 round 4 pushed** (6c555a7..4590e17).
  - Fixes: H1 (header controls never shrink; 44×44 tokens; company monogram below 640 px; the rule is written in TOKENS.md "Header band"), L1, L2, N-1…N-5.
  - Gates: format, lint (i18n crm 113 keys), typecheck, build all exit 0; tests **660/0**.
  - Implementer's browser checks: 30 geometry runs, keyboard checks, 36 axe runs with 0 violations of any impact.
  - **Owner question:** below 640 px the active company shows as initials, so two companies with the same initials look alike until the menu opens. The pattern needs the owner's approval as a representative screen.
  - Code re-review and QA browser re-check dispatched.
- **CI incident (22 Dec evening):** #20 and #21 failed **gitleaks**, which scans the history of all refs. It flagged 2 `generic-api-key` matches on the pushed T04 branch: QA's synthetic test literals in `tests/Alias.Core.Tests/LoginRequestTests.cs:14` (8518d31) and `tests/Alias.Crm.IntegrationTests/Audit/AuditChangesRedactionTests.cs:72` (8cc9bb5d). They are not real secrets. The lead reproduced the result with the pinned image locally.
  - Action: the remote `m1/04-audit` was deleted; local commits are kept in `.claude/worktrees/m1-04`.
  - The backend agent was told not to push and to rebuild those values at runtime.
  - The lead will rewrite the two earlier commits before re-pushing. #20 CI was re-run.
- **#21 locked restore failed after #17 merged** (Npgsql/Testcontainers/xunit bumps). T06a was rebased onto main, and only the `Alias.Connect.Tests` lock file was refreshed (caf0d52). Locked restore OK, build 0/0, `dotnet test -c Release` **230/0/0**. Pushed with lease and if-includes.
- **Demo** worktree moved to T08 round 3 (d3aaa69) and restarted on :5180 (`fixtures/dev.html` 200, `favicon.svg` 200).
- **#20 re-run (attempt 3, run 51160393799):** gitleaks now passes. Only the Semgrep registry gate failed, with 0 findings and 0 missing rules but "2 files with errors: PartialParsing" under `--strict`. A local `p/csharp` run with the cached image located the errors:
  - class primary constructors in `LoginBodyHandlingTests.cs` (NonSeekableStream, FailingStream, RequestShapeCapture);
  - a trailing comma after a collection expression in an object initializer, in `AppConnectionSafetyTests.cs:220`.
  - **Fix 2712b2c:** plain fields and constructors, comma removed; test behaviour unchanged. The gate was not relaxed.
  - Results: local Semgrep 0 results / 0 errors; format clean; build 0/0; `dotnet test -c Release` **288/0**. Pushed (plain push); CI run 51173992034.
  - The T04 backend agent has the same rule (no class primary constructors; no trailing comma after a collection expression in an initializer).
  - **CI run 51173992034: success.** #20 and #21 are both CLEAN, waiting for the owner to merge (#20 first).
- **Owner pause (22 Dec, late) and resume (23 Dec).**
  - At the pause, T04 had 42 local commits (head 2096cac, flood-control hardening, test-first). Its handover draft reports 372/0 before the backend unit tests were added; the final verification was still pending. T08 round 5 had uncommitted changes.
  - Both agents were resumed on 23 Dec. Docker Desktop was restarted (engine 29.9.3). The demo server was restarted on :5180 (dev.html 200).
- **23 Dec — owner merged #20 (T03, squash 4ec93f5).**
  - #21 then conflicted in `docs/DEPENDENCIES.md`: both tasks added a §7.8. T06a was rebased onto main, keeping T03 as §7.8 and renumbering T06 to §7.9 (the handover reference was updated too).
    - Results: locked restore OK, format clean, build 0/0, `dotnet test -c Release` **390/0**.
    - Force-pushed with lease and if-includes (head 1ae8446). CI run 51439890505 **success**; #21 CLEAN, waiting for the owner.
  - **T08 round 5** (backend-free web work, head 834bae9). Implementer gates all exit 0; web tests **689/0**; 66 axe runs with 0 serious or critical.
    - **Code re-review: APPROVE WITH NITS.** N5-1 (TOKENS.md still mentioned the removed `title`) is fixed in b46ae26.
    - The lead ran `pnpm run format:check`, which the read-only reviewer could not: exit 0.
    - Reviewer observation for T09: in the fr UI an Arabic company name is left-aligned in the menu (no `dir="auto"`).
    - The QA browser re-check is running.
  - **T04 finished by backend** (417/0) and taken over by the lead:
    - **History rewrite:** a non-interactive rebase gave the two QA commits that introduced the gitleaks-flagged literals (8cc9bb5, 8518d31) the runtime-built values, and dropped the separate fix commit 2d785de. A backup is kept as the local branch `backup/m1-04-pre-rewrite`, never pushed.
      - 0 literal hits in the new history. Pinned gitleaks v8.30.1 over `origin/main..m1/04-audit`: **no leaks found**.
    - **Semgrep:** two more PartialParsing spots in T04 source (a trailing comma in a `with { }` expression in CoreAuditWriter; a nested index initializer in `Problems.ValidationFailed`). Rewritten in a78779a; local p/csharp: 0 results / 0 errors.
    - Rebased onto main 4ec93f5. Results: locked restore OK, format clean, build 0/0, `dotnet test -c Release` **417/0**.
    - **Pushed `m1/04-audit`** (16 commits). Code, security and QA reviews dispatched in separate contexts.
    - When #21 merges, T04 will need its DEPENDENCIES section renumbered to §7.10.
- **23 Dec, later — owner merged #21 (T06a, ea4b350).**
  - **T08:** rebased onto ea4b350; DEPENDENCIES section is now §7.10. Lead gates: frozen install, format, lint, typecheck and build exit 0; tests **689/0**. Force-pushed.
    - **QA round 5 re-check: PASS WITH NOTES.** D1/D2/D3/D5/D6 fixed; no regressions; 0 serious or critical axe findings.
    - New Nit N5-a for T09: below about 400 px the company menu touches the screen edge (Radix `collisionPadding` not set).
    - **PR #23 opened**, CI running.
  - **T04 security review: APPROVE WITH CONDITIONS.**
    - F-01 Medium: the guard trusts the in-memory CompanyId, so a stub entity could UPDATE or DELETE another company's row. Fix: make CompanyId a concurrency token, plus an AT. Must be fixed before T05.
    - F-02 Medium: flood control lets an anonymous flood or overflow hide other actors' denials. **The owner must accept this for M1**; it must be fixed before internet exposure.
    - Lows F-03…F-08; Info F-09…F-13; an F-10 gate before T06b.
  - **T04 code review: CHANGES REQUESTED.**
    - M-1: unit-of-work behaviour tests are missing.
    - M-2: rebase onto ea4b350 and renumber DEPENDENCIES to §7.11 (T08 holds §7.10).
    - M-3: both CI scripts from a fresh clone.
    - L-1…L-7 and nits; L-5 adds `CrmAccountUpsertPort` to the T06b follow-ups.
  - **Process lesson:** reviewers and QA must each get their own worktree or clone. Sharing one caused locked binaries, and QA's exploratory files broke the reviewer's build.
  - **T04 QA: PASS WITH NOTES** (finished as the pause began).
    - Full suite **417/0**. Every in-scope criterion (AT-M1-08, 16, 18, S-05, R3-1/2/3, N-1, N-2) maps to passing tests. No QA test weakened.
    - D1 Low: doubles in exponent form bypass the 8 KB cap (the same issue as code L-2 and security F-13).
    - D2 Low, latent: writer truncation can split a surrogate pair, so the insert fails.
    - Gaps: no test asserts the EventId 4101/4102 logs; N-1 has no committed behavioural test.
    - QA's exploratory probes are saved in the scratchpad `exploratory\` folder and removed from the worktree.
  - **Next:** T04 fix round 2 (backend; the database agent if F-01 changes the model snapshot) covering M-1…M-3, F-01, F-03…F-05, F-07, F-08, F-11, F-13, L-1, L-4, L-6, L-7. Then re-review and the PR.
- **Owner pause (23 Dec).**
- **24 Dec, resume. The owner merged #23 (T08, 11ca830).** Main now has T03, T06a and T08.
  - T04 was rebased onto 11ca830. DEPENDENCIES conflict resolved: T04 is §7.11; the handover reference was updated.
  - **T04 fix round 2 dispatched** (backend):
    - code review M-1, L-1…L-7 and nits;
    - security F-01, a reduced F-02, F-03…F-07, F-11, F-13;
    - QA D1/D2 and the log and N-1 test gaps.
    - F-01's model-snapshot change, if any, goes to the database agent.
    - F-08, F-09, F-10 and F-12 are follow-ups.
  - Docker engine 29.9.3 is up. The demo worktree is on main 11ca830, served on :5180 (dev.html 200).
  - **T04 fix round 2 done** (backend, 15 commits 605a8ef..4fc7115, not pushed).
    - Baseline after the rebase: **519/0**.
    - Final: restore, format and build 0/0; Semgrep p/csharp 0 results / 0 errors (177 files); tests **623 total, 622 passed, 1 failed**.
    - The failing test is QA's `AnonymousDenialsAreKeyedOnTruncatedIp`: 14 distinct names now give 14 first-denial rows by design.
      - **Lead decision:** QA adapts the stimulus (one repeated name from several addresses in the /24) and keeps the S-05 intent. QA dispatched.
    - **Flood control, final design.** The design changed three times this round on automated security-guidance scan findings. The lead fixed the final shape:
      - the first denials of each key are always written;
      - login keys are an HMAC of the normalised submitted name, identical for known and unknown names, and never stored;
      - per-actor LRU cap;
      - separate pools for authenticated and anonymous actors, with an overflow warning (EventId 4103);
      - aggregate ceiling per (action, actor, validated company) of 160 written rows per window; only written rows count.
    - **F-01:** `CompanyId` is a concurrency token on the 8 company-owned entities. No schema change: MigrationTests passes and `migrations add` produces empty Up/Down. The snapshots will pick up `.IsConcurrencyToken()` at the next migration (database agent). No migration was written.
    - **Owner residuals (handover "Open points" 4):**
      - once the aggregate is spent, further denials (including first denials for new names) are summarised by one throttled row until the window renews;
      - flood-control state is per host;
      - the suppressed count is lost when an idle aggregate is swept;
      - the write-or-skip timing difference;
      - the HMAC key is per process.
    - **Deferred:** N-2/N-4/N-5, a distinct-target count, F-08, F-09, F-10, F-12.
  - **QA adapted S-05** (b25f1bd): one repeated name from three addresses in a /24 gives PermitLimit rows + 1 throttled row, plus a new aggregate-ceiling test.
    - Full suite **624/0**.
    - QA note: the per-account login limiter (10 per name per 5 min, 429 with no row) means one repeated name never reaches the throttled row with production defaults.
  - gitleaks over `origin/main..m1/04-audit`: no leaks. **Pushed with lease (b25f1bd).**
  - A fresh-clone `ci.sh` run started (log in the scratchpad: `ci-t04.log`).
  - Round 2 re-reviews dispatched, **each in its own worktree** (`.claude/worktrees/r-t04-code`, `r-t04-sec`, `r-t04-qa`, detached at b25f1bd).
- **Owner pause (24 Dec).** The three re-reviewers were asked to stop and report. All three gave **provisional, incomplete** reports.
  - **Code (APPROVE WITH NITS so far, verdict withheld).**
    - Only DenialFloodControl.cs and part of the diff were reviewed.
    - Findings:
      - L-A: when the aggregate is null, the key gets a partition with no ceiling;
      - L-B: a sweep/Track race leaves a live partition untracked by the LRU;
      - nits N-A…N-C.
    - Not yet reviewed: M-1, the L/N fixes, F-01, F-04…F-07/F-11/F-13, b25f1bd, the test run (task b8vvvu6cj in the reviewer's worktree).
  - **Security (APPROVE WITH CONDITIONS, provisional, code reading only).**
    - P-01 Low: the same issue as L-A. Fix: route to `pool.Overflow` plus 4103.
    - P-02 Medium (residual wording): the anonymous "actor" is a whole /24 or /32. On IPv6 the per-IP login limiter (full address) does not stop one attacker spending the /32 aggregate. M2: per-IP limiter on /64.
    - P-03 Low (residual wording): about 625 networks can force the anonymous pool into overflow.
    - P-04 Low: the F-01 tests lack Attach/modify.
    - P-05 Low: the name nets miss accented and French/Moroccan names (tél, courriel, gsm, cin, mdp, motdepasse, jeton). Fix: FormKD and drop Mn.
    - P-06 Info: 429s and lockout transitions are not audited (from T03); the owner should accept this.
    - P-07: no enumeration; company keys cannot be spoofed.
    - The handover's Tests and Deviations sections are stale on QA's S-05 test.
  - **QA (PASS WITH NOTES, provisional).**
    - The unit, architecture, Connect and Crm assemblies pass. The integration assembly did not complete (stopped at the pause). No probes ran.
    - Tests exist for D1, D2, 4101, 4102 and N-1. No QA test was weakened.
    - S1 is the same as L-A/P-01. S2 Info: aggregate and partition windows are not aligned (bound ~193, not 177).
    - Notes: English-only name nets; U+2028/2029 accepted by objectId.
  - **Resume plan:**
    1. Small backend round 3: L-A/P-01/S1, L-B, P-04, P-05 (FormKD plus French/Moroccan terms), U+2028/2029, residual wording (P-02, P-03, P-06, S2), stale handover sections.
    2. Record the fresh-clone ci.sh result (task br0ryp4s3, log `ci-t04.log` in the scratchpad).
    3. Re-run the reviews to completion in the r-t04-* worktrees.
    4. Open the T04 PR, then the owner decisions.

- **26 Dec: T04 fix round 3 (461d329) pushed; draft PR #24 opened.**
  - Implementer: 690/0; Semgrep 0 results / 0 errors. gitleaks over the branch: no leaks.
  - **Code re-review: APPROVE WITH NITS. Security re-review: APPROVE.** No must-fix findings. QA still running.
  - **Unstable local test runs.** Code reviewer: 114 failures, then 690/0. Security reviewer: 5 failures, later 1 (a timing guard, "inconclusive"). Fresh-clone `ci.sh`: **70 of 690 failed**.
    - Cause in the fresh-clone log: SocketException 10048, local port exhaustion on Windows. The fixtures use `Pooling = false` and several full suites ran at once. The causes of the reviewers' failures were not captured.
    - The CI run on #24 (51935304258) is the uncontended check. The PR stays a draft until CI is green and QA has reported.
  - Fresh-clone `ci.sh`, other gates so far: toolchain FAIL (known Node drift); the rest PASS up to and including the Semgrep registry scan.
  - **Backlog:** pool connections in the integration fixtures; isolate window-based timing tests; refresh model snapshots at the next migration; code FU-3 to FU-6; security FU-2 and FU-3.
  - **T05:** QA is writing the acceptance tests first in `.claude/worktrees/m1-05`.
- **26 Dec: T04 reviews complete, CI green, residual risks accepted.**
  - **QA: PASS WITH NOTES**, no must-fix. 21 failures while another suite ran (port exhaustion), then **690/0** alone.
  - **GitHub CI on #24 (run 51935304258, 461d329): success, 690/0.** Fresh-clone `ci.sh`: 17 of 19 gates PASS; toolchain (Node drift) and `dotnet test` (port exhaustion) FAIL.
  - **D-36 (owner, 2026-12-26): five T04 residual risks accepted for M1 only.** Revisit before any internet-facing release.
    1. A flood of failed logins can suppress individual audit rows for others, mainly on the same network, until the window renews; one summary row is written. About 625 networks can affect others.
    2. 429 rejections and lockouts are not audited (M2).
    3. Flood-control state is per process and lost on restart.
    4. User names are stored in clear in audit rows; interim personal-data rule until the legal review.
    5. Bulk updates and raw SQL bypass the write guard; ERP sync contexts are not covered until T06b.
  - #24 marked ready for the owner to merge.
- **26 Dec: owner merged #24 (T04, b99faaa). T05 and T06b under way.**
  - **T05 tests-first done** (QA, 7 commits, rebased onto b99faaa). QA's results before the rebase: .NET 907 total, 645 passed, 262 failed as intended (feature missing); all 624 existing tests pass. Web api-client 136 passed, 5 failed as intended.
  - **D-37 (lead), answers to QA's T05 questions:**
    - the audit API keeps its T04 top-level message keys and gains the list-form `errors`;
    - a non-GUID id or unknown path gives a signed-in user the deny-by-default 403;
    - cross-company reads give 404 with no denial row;
    - QA's pinned details (validation keys, idempotency, OpenAPI, policy guard) are confirmed;
    - backend updates the server keys in the web `contract.ts`.
  - T05 backend implementation and T06b tests-first (QA) dispatched. T06b runs filtered tests only, to avoid port exhaustion.
  - **CI on `main` for b99faaa (#24): success.**
  - **T06b tests-first done** (QA, 6 commits on `m1/06b-connect-api`, head 288eb26, local only). Build 0 warnings, format clean. Filtered runs: Connect integration 128 total, 58 passed, 70 failed (feature missing); the 54 existing Connect tests pass; Connect.Tests 45/49; Architecture 15/19; SeederTests 22/23. Not run: full suite, `scripts/ci`, Semgrep, gitleaks.
    - Limit: most new HTTP tests stop at the first 403 (route not mapped), so their later assertions have never run. Test defects go back to QA; the implementer does not edit them.
    - Lead reviewed the edits to existing tests (`SyncRunTests`, `SyncSafetyTests`, `SeederTests`, `DependencyRules*`): they follow ADR-0014 and the real audit JSON; none is a weakening. `ConnectHarness.cs` goes to the code reviewer.
  - **D-38 (lead), answers to QA's T06b questions:** see "Lead decisions" in the T06b brief. Implementation starts after T05 merges.
    - QA then added the D-38 cases (3c9949e, 2babaab, local): Connect integration 132 total, 58 passed, 74 failed as intended.
  - **T05 implemented** (backend, head 29e1077, pushed; no PR yet). Implementer's results: 991 .NET total, 990 passed, 1 failed (empty `Idempotency-Key`; TestServer drops empty headers, QA is checking); web 694 passed; Semgrep 0 errors. Lead: gitleaks no leaks, 13 commits; no migration or snapshot change.
  - **T05 review round 1:**
    - Security: **APPROVE**, 5 Low, 6 Info.
    - Code: **CHANGES REQUIRED**. M-1 Medium: the idempotency filter completes on `RequestAborted`, so a client disconnect loses the record (affects T06b). M-2: the empty-key test is red (QA).
    - QA: running.
    - Fix round 1 dispatched on `m1/05-fix1`: M-1, plus the format-character rules below.
  - **T05 ready: PR #25 open** (head 491d100), waiting for CI and the owner's merge.
    - Round 2: security **APPROVE**, code **APPROVE WITH NITS**; QA **PASS WITH NOTES** at 7d1f089 (998/998 .NET, 694 web), before the fixes were combined.
    - Combined branch (lead): full .NET suite 1168/1168, build 0 warnings, Semgrep p/csharp 0 errors, gitleaks no leaks (19 commits). Not run locally: `scripts/ci.sh` as a whole, Trivy, fresh clone.
    - Accepted for M1: a stored account value that breaks the new rules sends that account's next ERP change to the dead letters.
    - More backlog: other invisible characters in codes (variation selectors, fillers); minimum name length counts invisible characters; character rules in the web form (T09); log a warning when the 10 s completion limit is hit; test a timeout during commit; N-06 test reads registered policies directly; case-sensitive codes (`CLI-1` and `cli-1` can coexist): product question for the owner.
  - T06b is rebased onto the T05 branch so that coding can start before the merge; it moves to `main` afterwards.
  - **PR #25 merged (T05, 1e810ee)**, CI green, tree identical to the reviewed branch. T06b implementation running (`integration`); it moves to `main` when the agent reports.
  - CRM V1 design pack (D-35 item 6) dispatched to the `architect`, branch `docs/crm-v1-design`. No implementation until the owner validates it.
  - **Resumed by the owner.** T06b is rebased onto `main` 1e810ee (head c8f938b, build 0 warnings); the `integration` agent and the `architect` are running again. The pause notes below are kept as history; commit ids changed with the rebase.
  - **D-42 (owner, 2026-12-26): Moroccan accounting and data protection requirements supplied; build without waiting for the consultations.** They complete O-07, O-08, O-13 and O-15.
    - Accounting: VAT codes TVA20 (20%), TVA10 (10%), EXO (0%, exempt), HORS (outside scope) in a tax master with effective dates, company scope, classifications, exemption reasons and history; several rates per quote; nothing hardcoded. Decimals: quantity 3, unit price 4 (both configurable), discounts 2, amounts at currency precision. VAT rounded per tax group; rounding methods configurable to match Sage X3 and Sage 100; calculation snapshots kept.
    - Quotes: full list of document mentions, print templates per company, quote and invoice kept as separate document types, revisions with version history, configurable numbering engine (default `DEV-2027-00001`), number given at issue, cancelled numbers never reused.
    - Privacy: configurable retention engine (provisional: inactive prospects 3 years, rejected leads 12 months, active customer contacts for the relationship, former ones 3 years, backups 90 days, accounting documents under mandatory retention 10 years), legal holds, and a privacy administration module (requests, export, correction, erasure and anonymisation with human approval, restrictions, objections, deadlines, refusals). Approved erasures are applied again after a backup restore.
    - **Limits set by the owner:** the defaults are approved for development and synthetic-data tests only, not as legal certification. D-12 validation stays mandatory before any real customer deployment, and the production compliance gates stay blocked until then.
    - **Design update written** (branch `docs/crm-v1-compliance`; lead checked the worked example and the gate and security edits). #26 merged. PR to follow.
    - **D-44 (owner, 2026-12-26, "all as recommended"):**
      - O-17: a revised quote keeps its number and adds the version (`DEV-2027-00001 rév. 1`).
      - O-18: the company logo may be uploaded without a malware scan. Exception to SECURITY.md for the logo only: administrators, PNG, strict checks; disabled in `live` mode until `security-reviewer` has reviewed the implementation.
      - O-19: audit rows are never edited, only whole expired periods are deleted. The ADR-0006 amendment still has to be written and shown to the owner before it applies.
      - The four readings of the text and the gates PP-18 to PP-20 are confirmed.
    - **Re-estimate:** 13.75 times the accounts module instead of 10.25; a demo on synthetic data needs 11.5. The 2.25 for privacy requests, retention, purges and the logo can wait until just before the first real customer. Longest chain to the demo about 5.5 to 6.5. End of February is even less likely.
    - Not verified: the text of the tax code articles and Law 09-08, the retention periods, and which rounding method matches Sage. These go to D-12 and the sandbox tests.
  - **D-41 (owner, 2026-12-26, "all as recommended"): CRM V1 design pack validated; O-01 to O-16 decided as recommended.** This includes the order of cuts (O-16).
    - Still needed from outside: the accountant on O-07 (VAT, rounding, mandatory mentions) and O-08 (quote numbering); the legal adviser on O-13 (retention periods). Building can start; quotes cannot be accepted, and no real contact data used, before those answers.
    - Coding starts after M1 closes (plan item F0).
  - **T06b, plugin finding (Medium) on `ConnectEndpoints.cs`:** the `connect.sync_run.started` row is not atomic with the run. This is the known limit of D-38 item 4. Triage: no change mid-implementation; the security reviewer assesses it and the suggested fix (write the row in the transaction that inserts the run).
  - **D-43 (lead, 2026-12-26), replaces D-38 item 4:** a second plugin finding showed the started row being written after the run, which can lose it in more cases. It is now written in the transaction that inserts the run row, before any ERP call; if it cannot be written, no run starts. Done in 166d465.
  - **T06b implemented** (`integration`, head 3458a16, pushed; no PR yet). Implementer's results: 1268 .NET total, 1266 passed, 2 failed (QA tests, claimed to be test defects; QA is checking); web 694 passed; Semgrep 0 errors. Lead: gitleaks no leaks; no migration, web or CI change.
    - Cause found on the way: a row written to `core.audit_events` in the request transaction could block the runner's own audit writes. Rule: the request transaction must not write to a table the runner writes to.
    - Limits: two pooled connections per HTTP run; databases seeded before T06b need a new seed; no rate limit on the sync endpoints.
    - **Review round 1.** Code: **CHANGES REQUIRED** (CR-1 Medium). Security: **CHANGES REQUIRED** (SEC-1, the same problem: Medium for M1, High for a real deployment). QA: **PASS WITH NOTES** at 9360896: 1273/1273 .NET, 694 web; the two failing tests were test defects and are fixed.
      - The problem: many simultaneous sync starts can use up the shared connection pool and block every company for up to 15 s, and can leave a run stuck in `running`.
      - Fix round 1 on `m1/06b-fix1`: non-queuing caps per company and per host, taken before the request transaction opens; start-up check against the pool size; bounded retries when finishing a run; plus CR-2, CR-3 and SEC-2 (QA saw driver text in `errorSummary`).
      - Confirmed closed by security: company isolation (F-10), credential binding (F5), start audit row (D-43), mock gating (F9), lease and timeouts (F8).
      - **Fix round 1 done** and combined with QA's commits (head 6a7f984, local). Implementer's full run: 1293 total, 1288 passed, 5 failed (QA cases that pinned the old behaviour; QA is adapting them). Re-reviews running.
      - Accepted by the lead: defaults of 10 simultaneous runs per host process and 5 per company; a pool of at least 2 × host cap + 10, checked at start-up; a replay also needs a slot; recording the end of a run can take up to about 47 s when no connection is free.
    - **T06b ready: PR #28 open** (head e7257e7, on `main` after #27), waiting for CI and the owner's merge. Round 2: code **APPROVE WITH NITS**, security **APPROVE**, QA **PASS WITH NOTES**. Final code: 1296/1296 .NET; Semgrep 0 errors; gitleaks no leaks (27 commits). Not run locally: `scripts/ci.sh` as a whole, Trivy, fresh clone.
      - More backlog. Before a real multi-company deployment: a cap per user across companies (SEC-9). Before the first real adapter: redact JSON-escaped credentials in logs (SEC-12). Others: the 503 text when a run may exist (CR-11, SEC-10), user and company in the limit log (SEC-11), shutdown tests (CR-13), a misplaced comment (CR-14).
  - **D-40 started:** branch `m1/d40-account-codes`, on top of T06b. QA writes the tests first, then `database` does the migration and the rules.
  - **#28 merged (T06b, 983af4c)**, CI green, tree identical to the reviewed branch. T09a started (`backend`, branch `m1/09a-host-demo`): the host serves the web app.
  - **T09 brief written** (`docs/milestones/M1-tasks/T09-e2e-and-demo.md`), in three parts. **Gap found:** the CRM host serves no web files, and the web app has only run against its fake server; T09a closes this first. T09b (web backlog) started on `m1/09b-web-backlog`.
  - **D-45 (owner, 2026-12-26): custom fields are added to the CRM V1 design.** An administrator adds fields per company, without a developer.
  - **Custom fields design written (433316d, branch `docs/crm-v1-custom-fields`, gitleaks clean); approved by the owner the same day (D-46).** File: `docs/design/crm/21-custom-fields.md`.
    - **O-20 (decided, D-46):** custom fields on quote lines come after V1.
    - **O-21 (decided, D-46):** cuts, if needed, start with global search, then custom fields on tasks and activities, then custom fields in CSV.
    - **Size, in accounts modules:** whole CRM V1 13.75 -> 15.5; demo on synthetic data 11.5 -> 13.25. The end of February is less likely again.
  - **Paused, then resumed by the owner, 2026-12-26.** The three agents continue from the WIP commits below (local, not pushed). Nothing below is finished or reviewed yet:
    - **PR #29** (custom fields design): **merged** (22c38ba), CI green.
    - **D-40** (worktree `d40`): tests written first and rebased onto `main` (952ea28). QA targeted run: 95 cases, 40 pass, 55 fail because the rule does not exist yet (expected). `database` now writes the migration and the rule. Lead answers to QA:
      - "Same code" follows Unicode case folding: `ß` = `SS`, `ς` = `σ`; Turkish `İ` and `ı` stay different from `i` and `I`.
      - A collision stops the migration with the company and account ids, without codes or names.
      - Existing decomposed codes are rewritten to NFC (same visible text). Search text is normalised too.
      - Backlog, Low: search without case depends on the database locale (existing behaviour).
      - **Implemented** (41b76c8, 3b968a9, handover 4675922; not pushed). Implementer's run: full .NET suite 1399/1399, build and format clean, Semgrep 0 findings. Lead: gitleaks clean, no QA test line removed. Code and security reviews running.
      - **Reviews of 4675922:** security APPROVE (4 Low, 4 Info); code CHANGES REQUESTED for one test gap (CR-1, Medium: the special-letter rule is not pinned by a test), no defect in the product code. Fix round 1 running: `qa` in `d40`, the length bound before NFC on `m1/d40-fix1` (worktree `r-t05-code`), to be combined.
      - **Fix round 1 combined at cf2ffab:** code re-review APPROVE; gitleaks clean; Semgrep 0 errors, 0 findings. Full .NET suite (lead): 1409/1409. **PR #30 merged by the owner (76e5e05)**, CI green, `main` identical to the reviewed branch. QA's mutation check: with `lower()` instead of `casefold`, 8 tests fail.
      - **Lead decision, exception to ADR-0006:** the migration's NFC rewrite writes no audit event. Valid only while databases hold synthetic data.
      - **Gate, before real customer data:** if this migration ever runs on real data, export the rewritten ids first. A manual code correction needs a named approver, a condition on company and account, a checked row count and a record (actor, time, company, account, reason).
      - **Gate, before the first real ERP adapter:** length limit per value in `SyncRunner.RecordProblem`; check the ERP's codes for case variants.
      - Backlog, Low: refuse default-ignorable characters, noncharacters and non-ASCII spaces in codes; `conflict:code` also when an ERP insert loses a race; migration command timeout.
      - **For the demo image (T09a/devops):** the host must run with ICU. With `InvariantGlobalization`, codes are silently not put in NFC.
    - **T09b** (worktree `m1-09b`, rebased onto `main`, 7e22a6f, not pushed): all six brief items done. Implementer's run before the rebase: 916 web tests, format, lint, typecheck and build pass. Browser checks in Chromium only, in fr, en and ar at four widths. Code review running.
      - After the rebase (lead run): format, lint, typecheck, build pass; 916 web tests pass.
      - **Code review of 7e22a6f:** CHANGES REQUESTED. CR-1 (Medium): with text of the other direction, the search text runs under the icon. CR-2: no test for the menu margin. The web rules match the server's. Fix round 1 done, with the small points CR-3 to CR-8, a message for a too-long search and a static scroll-lock rule.
      - **PR #31 merged by the owner (05844fd)**, CI green. Lead run on ee0ea0b: 932 web tests, format, lint, typecheck, build pass; gitleaks clean. Code re-review: APPROVE WITH NITS. Backlog: R2-1 (Low, code length counted before NFC in the form), R2-2, R2-3 (Nit).
      - To do: native review of the Arabic texts, before a customer uses them.
    - **T09a step 1** (worktree `m1-09a`, 0812579, not pushed): the host serves the built web app. The path from sign-in to sign-out works in Chromium, Firefox and WebKit over `https://localhost`. Full suite once, before the last two changes: 1359 of 1360 pass, the failed test since corrected; to be run again on the final code.
      - **Over plain HTTP it does not work:** antiforgery refuses to issue a token (500), and WebKit does not send the session cookie back. **Lead decision:** the demo uses HTTPS on `localhost` with a locally generated certificate; no check is relaxed.
      - **Lead decisions for the demo data:** fixed ids for the mock ERP connections; about 40 synthetic accounts in Atlas, to show paging.
      - **Security review: APPROVE** (4 Low, 4 Info). **Code review: CHANGES REQUESTED**, one test gap (CR-1, Medium: the list of anonymous endpoints misses short-circuited ones; none is wrongly open today).
      - **Fix round 1 done**, rebased onto `main` (bf00194): all nine points; gitleaks clean, Semgrep 0 findings. Three file-link tests are skipped on Windows (rights) and should run on Linux CI.
      - **PR #32 open** (71b775f). Full .NET suite on bf00194 (lead): 1480 passed, 0 failed, 3 skipped. Re-reviews: security APPROVE, code APPROVE WITH NITS. The owner enabled auto-merge.
      - **CI of #32 failed** (run 52009198495): 1482 of 1483 passed, 0 skipped, so the file-link tests ran and passed on Linux. Failed: `SyncRunHostOptionsTests.CompanyLimitMustBeBelowTheHostLimit`, `ObjectDisposedException` instead of the setting name. This is the race of CR-5 (test tool, not the product). Not re-run to get green: `qa` fixed the shared test helper (403a943, tests only): with the timing window widened, 51 of 72 cases fail the old way and 0 the new way; 5 runs in a row pass. Review APPROVE; full suite 1480 passed, 0 failed, 3 skipped (Windows). Pushed; CI green. **#32 merged by the owner (494e742).** Backlog, Info: a time limit in `HostStart.RefusalAsync` (RR-2).
      - Backlog, before the first Windows deployment: RR-1 (Low), the link check also refuses files optimised by Windows deduplication.
      - **Defect found with the larger demo data:** the account list sorts by bytes (`Écureuil` after `Zellige`). **Lead decision:** one language-neutral ICU order for every user, independent of the database locale. Branch `m1/sort-names` (9afac0b, on 05844fd, not pushed): migration `AccountNameOrder`, collation `und-x-icu` on the ordering and the index. Implementer's targeted run: 123/123. **PR #33 open** (56507e1). Full .NET suite (lead, 9afac0b): 1415/1415; gitleaks and Semgrep clean; code review APPROVE WITH NITS (operator notes corrected). The owner enabled auto-merge. **CI of #33 failed** (run 52011087157, 1414 of 1415): `AccountCodeIndexTests.CodeSearchUsesTheIndex`, not the race of #32. On a nearly empty table the planner may choose the new name index for the search by code. 
      - **The failure pointed to a real slowdown: #33 must not merge as it is.** For a company missing from the statistics (first ERP sync or import), the search by code can read the whole company through the new index: 128 to 454 ms instead of 0.05 ms for 180,000 accounts, for every record. Answers stay correct. `main` has the same kind of problem for the lookup by id.
      - **Lead decision:** fixed in this branch, on documented planner behaviour (first candidate: no per-value statistics on `company_id`), not by index creation order. The migration is changed, because it is not merged. `database` is working on it. The plan test is already deterministic (e01fffe, not pushed).
      - **To do when both #32 and #33 are merged:** run the full suite on the combined `main`.
      - Backlog, Low: `GET /connect/connections` sorts names with the database locale too. Digits sort one by one (`10` before `2`).
      - **Step 2 started:** `devops`, branch `m1/09a-demo-package` (worktree `m1-09a2`): image, `deploy/compose.demo.yml`, `docs/runbooks/DEMO.md`.
        - **Built** (9f042a9 on 494e742, one commit, not pushed; gitleaks clean). Implementer's results: from a clean clone to a working app in 2 min 28 s with the base images already downloaded; image 253 MB, non-root, no shell; works in Chromium, Firefox and WebKit; stop and start keep the data; the port is not reachable from other computers. The demo is stopped.
        - Not run yet: the full .NET suite on this branch (waits for the end of the database measurements of #33). One test (Unix file modes) is skipped on Windows and must run on Linux CI.
        - **9 HIGH vulnerabilities in the image** (8 in .NET runtime 10.0.15, 1 in glibc). **Lead decision:** no exception. Review now; move the base image to `aspnet:10.0.16-noble-chiseled-extra` (0 HIGH, built 2026-12-15) on 2026-12-29, when the 14-day rule allows it; test the demo on it; merge only then.
        - **For the owner, before an image goes to a customer** (does not block the demo): the licence policy refuses the Ubuntu packages of the image (GPL/LGPL, for example glibc).
        - Code review and security review of 9f042a9: **stopped by the pause before any result; start both again from the beginning.**
    - **PAUSED by the owner, 2026-12-26 (evening).** No agent is running, the demo is stopped, all worktrees are committed. To resume:
      1. **#33** (worktree `sort-names`; three local commits after the pushed 56507e1, the last one documentation). Measurements finished and saved in `sort-names-handover.md`: removing the statistics (A) makes the list slower (first page up to 236 ms, page 590 687 ms); the new form of the two lookups (B) reads 3 or 4 pages at most in every case measured. **Direction: B.** Then tests, code re-review, rebase onto `main`, full suite. **Auto-merge is on: push only after all of that.**
      2. **T09a step 2** (9f042a9, worktree `m1-09a2`): code review in `r-t05-code`, security review in `r-t04-sec`, both already at 9f042a9; full .NET suite, not at the same time as another one; base image 10.0.16 from 2026-12-29; then the PR.
      3. Then T09c (Playwright suites) and T10 (review gate #2 and demo).
    - **Resumed by the owner, 2026-12-27.**
      - **#33:** `database` implements form B, with tests first.
      - **T09a step 2, reviews of 9f042a9:** security **APPROVE WITH NITS** (6 Low, 4 Info). Code **CHANGES REQUIRED**, 3 Medium: CR-1 `COMPOSE_PROJECT_NAME` overrides the project name, so `reset` could delete another project's volumes (confirmed by the lead with `compose config`; `--project-name` fixes it); CR-2 `sync` reports success when the refusal check or the sync fails; CR-3 two wrong statements in the runbook. Both scripts parse in bash, PowerShell 7 and 5.1 (lead).
      - Fix round 1 given to `devops`, with the small points. Backlog before a customer image: built in CI from a clean checkout with an expected file list, image scan gate, pnpm hash, mock adapter left out.
      - **Merge condition of the demo PR:** base image 10.0.16 (from 2026-12-29).
      - **#33, slow lookups fixed.** Form B alone was not reliable (65 of 192 plans still read the whole company). Implemented: form B with `SET enable_sort = off` / `RESET enable_sort` around the query (`AccountLookups`); 288 of 288 plans read at most 4 pages. **Lead decision:** these two constant raw SQL commands are allowed, limited to that class (PITFALLS).
        - Lead run at f830fa0 (rebased onto 494e742): 1490 tests, 1487 passed, 0 failed, 3 skipped (Windows only); build and format clean. Semgrep 0, gitleaks clean. Code re-review APPROVE WITH NITS. Only the handover changed after that. **Pushed (513341a). #33 merged (abff781)**: CI green, 1490 of 1490 passed on Linux, 0 skipped; the tree of `main` is identical to the reviewed branch, so this also covers #32 and #33 together.
        - Backlog, Low: LK-2 (test for an error between the two commands); the `UPDATE` of an account in a company missing from the statistics (about 30 ms for 180,000 accounts), run `ANALYZE` after a large first import; check other tables with several indexes on `company_id`.
      - **T09a step 2, fix round 1 done** (cb3818c, nits 4fb8317, not pushed): re-review APPROVE WITH NITS, CR-1 to CR-3 closed. Semgrep 0, gitleaks clean at cb3818c. Still to do before the PR: base image 10.0.16, scan, real run, full .NET suite.
      - **T09c suites written** (`qa`, branch `m1/09c-e2e`, worktree `m1-09c`, bd81536 on top of the demo branch, not pushed): real host over HTTPS, one command (`pnpm e2e`). Implementer's results on Windows: 62 of 62 as expected, three runs in a row, about 3 minutes, no retries; one of them is marked as an expected failure (E2E-1). Axe: 0 serious or critical. No isolation, permission, session or CSP defect found. Never run on Linux yet.
        - Defects: E2E-1 (Low, on phones the create button jumps 22 px while the list loads); E2E-2 (Low, the empty list suggests an ERP sync that has no screen); E2E-3 (the reserved scrollbar space cuts the header on short pages; seen by the lead in the screenshots). **Lead decision:** all three fixed before the demo, with the fake server aligned: `frontend-ui`, branch `m1/09d-ui-polish` on abff781 (**T09d**).
        - E2E-4 (Info): search needs the accents (`cedre` does not find `Cèdre`). Backlog, to decide with the CRM V1 search.
        - **CI gate `e2e` (20th) written** (`devops`, 12800ef, not pushed), inside the existing required check; green through `ci.sh` and `ci.ps1` on Windows (188 s and 219 s). On Linux 61 of 62: WebKit words the expected 401 console message differently there. Corrected by `qa` (d497af1): 62 of 62 in one full run in an Ubuntu 24.04 container. `devops` is improving two points of the failure report. The workflow itself has never run.
        - Proposal, not decided: a separate parallel job for `e2e`, about 5 to 6 minutes less per CI run (estimate).
        - 54 screenshots for the owner in the worktree `m1-09c`, `tests/e2e/test-results/screens/` (not committed), to be redone after T09d.
      - **T09d** (3ef67ff, not pushed): the three defects are fixed and the fake server is aligned. Lead run: format, lint, typecheck and build pass, 950 web tests pass; gitleaks clean. Code review APPROVE WITH NITS. It confirmed a defect that existed before: **F-1 (Medium), keyboard focus is lost at every page change of the list.** Accepted: F-3 (Low), F-5, F-7.
        - Fix round 1 done (F-1, F-2, F-4, F-6, and three similar focus cases). Re-review at c28be21: APPROVE WITH NITS, F-1 closed. Lead run at c28be21: format, lint, typecheck and build pass, **963 web tests pass**, gitleaks clean. **#34 merged (eda93b2)**, CI green, tree of `main` identical to the reviewed branch.
        - Backlog: R3-1 (Low, focus lost when the opener of a sheet is hidden), R3-2 to R3-4, in the T09d handover. New Arabic sentence `accounts.empty.text` for the native review.
      - **#22 (Dependabot, npm group): lead decision, not merged.** Checks fail; it mixes small updates with majors (TypeScript 7, jsdom 31). To be split after M1.
      - **Housekeeping:** Control Room updated; 16 merged worktrees removed, all branches kept.
      - **T09c on the new `main`:** demo branch (b7b7d79) and `m1/09c-e2e` (cbe9e74) rebased on eda93b2; the expected-failure mark of E2E-1 is removed. Lead run of `pnpm e2e` on Windows: **62 passed, 0 failed**, 2.8 min.
        - Reviews: security **APPROVE WITH NITS** (4 Low; no path found for a usable secret into the public report of a failed run). Code **CHANGES REQUIRED**: CR-19 (Medium), the company isolation test would miss a leak that shows only for a moment during the switch. The product prevents it today.
        - **Fix round 1 done** (01f53e1): CR-19 closed and proven with two temporary product changes (a leak of 30 ms, a late answer): the new test fails, the old one passed. Re-review found CR-28 (Medium): the new test counted accounts that other tests create in parallel. Fixed by the lead (f4d1c25): repeated twice 20 of 20, full run **64 of 64**. Independent code review of f4d1c25: CR-28 closed, **T09c APPROVE**, by reading only. A green `e2e` gate on GitHub is still needed before merge.
        - **All 20 gates on this branch (lead, Windows, 2026-12-27):** `ci.sh` at 01f53e1 passed 15 of 20. The other five come from this computer, not from the code:
          - toolchain: Node.js on the PC is 24.22.3, the pin is 24.14.0 (GitHub uses the pin). The PC now has the .NET runtime 10.0.16.
          - gitleaks, Trivy (2) and SBOM do not work in a linked worktree. Run at f4d1c25 in a fresh clone: both Trivy gates and SBOM pass; gitleaks is clean for the branch. With all local refs it reports the two known commits of `backup/m1-04-pre-rewrite`, which is not on GitHub.
          - .NET: 1502 passed, 0 failed, 4 skipped; web: 963 passed.
        - Not proven yet: the workflow on GitHub, and round 1 of the suite on Linux.
        - **2026-12-29:** rebased on the updated demo package (906261f, with the document fixes CR-29 and CR-30). `pnpm e2e` on .NET 10.0.16: 64 of 64, exit 0. Rebased on `main` after #36 (a84e021, same content), PR #37.
      - **Resumed by the owner, 2026-12-29 20:27 UTC.**
        - **PR #37 MERGED** (58b6c22, tree identical to a84e021). First run of the `e2e` gate on GitHub (52573874610): **20 of 20 gates, 64 of 64 browser tests** (gate 312 s), no evidence uploaded because nothing failed. The browser installation took 14 min 40 s because the Ubuntu download server was slow (222 MB in 13 min 57 s); the job took 29 of its 40 minutes. Backlog: a cache or a separate job for `e2e`. The upload after a failure is still unproven: check the first one by hand.
        - **Screens approved by the owner (D-14), 2026-12-29:** "looks good but i need to see other modules and then we will adjust of course, overall that very good". Reading: the M1 look is approved; the design tokens stay adjustable, and each new module is shown to the owner before its look is final.
        - **T10, review gate #2 started on 58b6c22:** `security-reviewer`, `code-reviewer` and `qa`, new contexts, M1 as a whole. `qa` maps the 21 acceptance tests, runs `scripts/ci.ps1` with Node.js 24.14.0 in the clone `.claude/worktrees/gate2`, and follows the demo runbook in an isolated copy. The volumes `alias-crm-demo_*` belong to the owner's demo: do not touch them.
        - **Dependabot #38** (24 npm packages, replaces #22, now closed): not merged, to be split after M1.
        - **Control Room dates updated (owner's request, 2026-12-29).** CRM V1 estimate by the lead, not a commitment: customer editing and custom fields 11 Jan to 1 Feb; contacts, leads, opportunities, tasks 2 to 11 Feb; quotations, conversion, CSV 12 Feb to 9 Mar; dashboard and search 10 to 15 Mar; review and complete demo on synthetic data 26 Mar; first real customer late April at the earliest. Launch 30 June 2027 unchanged.
          - Basis: longest chain of the delivery plan (about 6.25 to 6.75 times the accounts module), 4 to 6 working days measured for the accounts module, planned at 8. To be corrected around 1 February with the measured pace.
          - `docs/ROADMAP.md` is unchanged: moving the other products is the owner's decision. **Open cards:** D-47 (other products), A-05 (Sage sandboxes, 15 Jan), A-06 (accountant and legal adviser, 31 Jan).
        - Known gap: the "Container scan" row of REVIEW-GATES (M1 day 9) is not a CI gate. The host image was scanned by hand on 2026-12-29 (0 CRITICAL, 0 HIGH).
      - **Demo package, 2026-12-29: PR #36 MERGED** (ccd1cd6, identical to the reviewed 7cf9f41; GitHub 19 of 19 gates, .NET 1506 of 1506, 0 skipped). All .NET pins moved together: SDK 10.0.405, runtime 10.0.16, runtime image `10.0.16-noble-chiseled-extra`.
        - **Decision (lead):** the SDK image is the Alpine variant, because `-noble` was rebuilt on 2026-12-24, inside the 14 days. It only builds; the shipped image stays Ubuntu with ICU.
        - Trivy on both ALIAS images: 0 CRITICAL, 0 HIGH (was 9), 27 MEDIUM. Full .NET suite: 1502 passed, 0 failed, 4 skipped. Format, Semgrep and gitleaks clean. Demo run complete, then reset.
        - Code review of the update: APPROVE WITH NITS.
        - Still open: PostgreSQL image (1 CRITICAL, 70 HIGH on 2026-12-26; not changed), GPL/LGPL decision before an image goes to a customer.
        - **Lead decision (REVIEW-GATES):** `continue-on-error` is allowed on the browser installation step only, because the `e2e` gate itself fails when a browser is missing.
        - GitHub already requires approval for the workflow runs of all external contributors (read with the API on 2026-12-27).
      - **Demo branch, full .NET suite** (lead, b7b7d79 on eda93b2): 1506 tests, 1502 passed, 0 failed, 4 skipped on Windows (3 file links, 1 Unix file modes; they must run on Linux CI); format clean. To be repeated with 10.0.16.
      - **Order of the PRs:** T09d first; the demo package from 2026-12-29; then T09c, with the expected-failure mark removed.
      - Backlog with D-07 (real hosting): HSTS, forwarded headers, limits at the proxy.
  - **D-46 (owner, 2026-12-26): custom fields design approved; proceed.** Requirements added by the owner:
    - the architecture must allow line-level fields later without a major change; printable quote fields stay in V1;
    - custom fields on customers, contacts, leads, opportunities and quotes are never cut;
    - stable technical identifiers; names in fr, en and ar; order, default and mandatory settings; server-side validation; company isolation and object permissions;
    - audit of definitions and values; REST access, ready for CLI and MCP; issued quotes keep a snapshot of definitions and values;
    - V1 limits kept, but not hardcoded throughout the application;
    - "Do not reduce security or quality requirements to meet the deadline." The June 30, 2027 launch target is unchanged.
    - Lead reading: for personal and text fields the audit event says that the field changed, without the value (D-42 privacy). The owner is told.
    - V1: text, number, amount, date, yes/no and drop-down list; required, default value, names in fr, en and ar; on customers, contacts, leads, opportunities, tasks, activities and quotes; in forms, detail pages, CSV and the printed quote (optional there, frozen at issue).
    - After V1: list columns and filters, calculated and conditional fields, sync with Sage.
    - The support goes into the shared foundation, before the new screens. No effect on M1.
    - Design and re-estimate dispatched to the `architect`, branch `docs/crm-v1-custom-fields`. No implementation before the owner has seen it.
    - **T06b backlog:**
      - Before the first real ERP adapter: an allow-list for the hosts a credential may be sent to (SEC-7); no mock assembly in production artefacts (ADR-0014 gate).
      - Audit scope violations that happen during a run (SEC-3); rate limit on sequential starts (SEC-4).
      - No migrations while syncs run: write it in the upgrade runbook (CR-4). Lower priority: CR-5 to CR-10, SEC-5, SEC-6.
  - **#27 merged** (D-42 and D-44 design).
    - Backlog: ADR-0002 and ADR-0007 still use the name `Alias.Connect.Mock`; the mock sync steps are in `DEV-SETUP.md` §5 and move to the demo runbook with T09.
  - **CRM V1 design pack written** (architect; 13 files in `docs/design/crm/`, branch `docs/crm-v1-design`). **Proposed: 16 owner decisions, O-01 to O-16, in `00-overview.md`.** O-01 comes first; O-07 and O-08 need the accountant, O-13 the legal adviser. No implementation before validation.
    - **Schedule risk, for the owner:** the architect estimates about 10 times the accounts module, with a longest chain of about 5.5, and considers full scope by the end of February unlikely. The estimate rests on one completed module.
    - **Gaps outside the pack that a real pilot needs:** screens to create companies, users and roles (minimum Core), and roles outside the demo seeder.
    - To check before building: `security-reviewer` on the CSV upload position (no quarantine or malware scan for files parsed in memory); `pg_trgm` availability. The plan's three tracks share test time (REVIEW-GATES §6 allows two build-heavy worktrees).
  - **Earlier pause by the owner (26 Dec, usage limit).** Both agents were stopped mid-task. Nothing waits for a merge. To resume:
    1. **T06b** (`.claude/worktrees/m1-06b`, local only): adapter rename (1a06f0e), company-scoped contexts, timeouts, bound credentials and audit port (21bcd81), then a WIP commit for the seeder. None of it is verified or reviewed, and the HTTP endpoints, host composition, OpenAPI update, demo runbook and handover have no commit yet. Move the branch to `main` first: `git rebase --onto origin/main 491d100`. Then continue the `integration` agent with the T06b brief.
    2. **Design pack** (`.claude/worktrees/crm-design`): no file written yet; dispatch the `architect` again.
    3. Then T06b reviews and PR, D-40 (case-insensitive codes), T09, T10.
  - **D-40 (owner, 2026-12-26, "Yes"): account codes are case-insensitive within a company.** `CLI-1` and `cli-1` are the same code; today both can exist.
    - Lead's plan: keep the code as typed for display and compare without case; the second one gets the existing 409. Normalise codes to NFC in the same change (T05 backlog).
    - Needs a migration for the unique index, so the `database` agent owns it, with QA tests first. It starts after T06b, which changes the same ERP port, and before any real customer data.
    - ERP effect: two ERP customers whose codes differ only by case would conflict; the second goes to the dead letters. Check real ERP codes before the first customer sync.
  - **D-39 (lead), T05:**
    - Format characters (Cf, U+2028, U+2029): refused in `code` and `email`; bidi controls stripped from `phone`, other Cf refused; `name`, `city` and `search` accept only U+200C to U+200F and U+061C; `name` needs a visible character.
    - The Connect port applies the same rules, including the ISO country list; refused ERP records go to dead letters (for example Kosovo, `XK`).
    - TypeScript generation from the OpenAPI document waits until M2.
  - **T05 backlog:**
    - Before real customer data: purge expired `core.idempotency_records` (they hold contact details) and add the table to the threat model's retention section. Register it as a gate in `docs/REVIEW-GATES.md`; PP-05 and PP-06 do not cover it today.
    - Before the first update endpoint: separate a stale update from a company-scope violation (both give 404 today).
    - When the second CRUD module starts: move the LIKE escaping, paging and search helpers, and the generic OpenAPI conventions, to `Alias.Core.AspNetCore`.
    - Start-up guard: refuse a bare `RequireAuthorization()`.
    - Lower priority: NFC for codes; repeated `search`; duplicate JSON members; typed results; `<bdi>` for city, toast and drawer title (T09); 4 missing web translations (T09); size the pool for the transaction held during a sync (T06b); neutralise formulas in CSV exports.
- **D-35 (lead, 2026-12-26; owner asked for a faster pace with full CRM V1 scope, "i trust you"). Process changes, gates unchanged:**
  1. **Lows go to the backlog.**
     - Reviewers classify every finding as must-fix before merge (Critical/High/Medium, plus test gaps on acceptance criteria) or follow-up (Low/Info/Nit).
     - Only must-fix findings trigger another fix round. Follow-ups go to a tracked backlog with an owner task.
  2. **One re-review pass.** After a fix round, re-reviews check the must-fix items plus a regression check. They do not re-audit the whole diff.
  3. **The lead triages automated scan findings.** Implementers do not redesign on plugin scan output; the lead decides. T04 lost about a day to three flood-control redesigns.
  4. **M1 pitfalls checklist** handed to every implementer and reviewer: company scope and guard, audit and redaction, Semgrep-unparseable C#, gitleaks-safe test values, D-34 keys, rune-safe text, lock-file refresh after rebase.
  5. **CRUD module template** from Accounts (T05 API plus T08 UI): entity, permissions, company scope, audit, idempotency, list/detail/drawer, and tests. Contacts, leads, tasks and activities start from it.
  6. **Design packs batched.** One design pack for all remaining CRM V1 features (feature-design skill), validated by the owner in one sitting in early January, instead of feature by feature.
  7. **Parallel tracks after M1.** Three feature tracks, each in its own worktree with its own reviewer worktrees.
     - Migrations stay serialised through the database agent; one migration per track, merged in order.
  8. **Owner side (requested, not imposed):**
     - enable "auto-merge when green" on PRs, or merge once a day at a fixed time;
     - when pausing, let running agents finish their current step.
  - **Done:**
    - the owner enabled "Allow auto-merge" in the repository settings (verified `allow_auto_merge: true`). The protect-main ruleset requires "deterministic gates", so auto-merge waits for green;
    - pitfalls checklist written: `docs/milestones/PITFALLS.md`.
  - **Estimate:** full CRM V1 scope around end of February 2027 for the pilot gate, if parallel tracks hold and owner validation and merges keep pace. Not guaranteed. Reviewed weekly; slips are recorded with their cause.

### 2026-12-22 — resumed; usage guard removed; PR #15 unblocked
- **Owner decisions (2026-12-22):**
  - The usage guard is removed: the `usage-guard.mjs` PreToolUse entry was taken out of `.claude/settings.json` and the session-start notice updated. The script and its self-tests stay in the repository; the status-line usage display stays.
  - Full autonomy reconfirmed ("allow everything, no need to ask about commits"). Broad tool allow rules are in the gitignored `.claude/settings.local.json`. CLAUDE.md hard limits are unchanged: the owner merges; no production access, real customer data, ERP writes or purchases.
- **PR #15:** 8395aed bumps the five pinned ASP.NET Core / EF Core packages 10.0.15 → 10.0.16 (CVE-2026-133289 in Identity.Core). 10.0.16 was published 2026-12-08, so the 14-day rule is met.
  - Local `ci.sh` before Docker was started: restore --locked-mode, format, build, and all web gates PASS. Not passed: `dotnet test` and the 7 Docker gates (Docker Desktop was stopped), and the toolchain gate (this machine now has Node 24.22.3; CI pins 24.14.0, so it is a local drift only). GitHub CI on 8395aed is the authoritative run.
  - **GitHub CI on 8395aed: "deterministic gates" PASS (5m27s, run 51111197158).** `gh pr view 15`: MERGEABLE, merge state CLEAN. **Waiting for the owner to merge #15**, then #13.
- **T03 reviews (22 Dec, head after c4a965f/1f381b6):** code review CHANGES REQUIRED (build OK, full `dotnet test` 259/0/0): T03-2 (TRIGGER / CREATE startup check) and T03-L3 (deterministic H-01 test) were not delivered; plus L-1 broad catch, L-2 chunked-body test, two nits. Security re-check APPROVE (same two items as Medium/Low). A backend agent is on round 3.
- **T06a:** round 2 finished and pushed to `m1/06-connect` (86c21bf..3b85af4: 7a4ffbe, f1d4598 dead-letter duplicate check compares `payload -> 'changedAt'` as jsonb, 4360a82 stuck-stream test expects 21, 3b85af4 handover §9). Implementer's run: Release build 0/0, format clean, Connect 42/0, full `dotnet test -c Release` **214/0/0**. No ci.sh (locked restore waits for PR #15).
  - **Security re-check (22 Dec): CHANGES REQUIRED** (no Critical/High; Connect 42/0 re-run).
    - S-1 Medium, CONFIRMED: `ChangeMarker.Format` appends the **raw** external id of the page's last record to `sync_watermarks.change_marker`, even when that record was rejected as `credential-in-record`. A credential echoed into an id would be stored in cleartext. Fix: drop the `|id` suffix (diagnostic only, never read back) and add an integration test.
    - S-2 Low: the duplicate check matches on the cleaned id, so distinct rejected raw ids can collapse into one dead letter. Fix for M1: dedupe only when `storedId == record.ExternalId`, optionally compare the whole payload.
    - S-3 Low: the systemic rule (2+ records failing with one 22/23 SQLSTATE) lets a hostile ERP stall one connection. Record it in §9 known limits or narrow it.
    - S-4/S-5 Info: the Failed count includes non-inserted duplicates; CR/LF in ids reach log event 6009.
    - Confirmed fine: the query is parameterised (`SqlQuery<T>(FormattableString)`); company/connection scoping holds; control-character rules hold; no unbounded loop; the index is not an M1 risk.
  - **Code re-review (22 Dec): CHANGES REQUIRED.** Release build 0/0, format clean, Connect 42/0. Claims 1 (jsonb changedAt, same serializer, parameterised) and 2 (21/23 arithmetic) verified. F9/F11/L-4/L-5/N-2/N-3 are deferred with gates, acceptable.
    - M-1 Medium: the systemic-SQLSTATE rule (T06a-5) never sees accounts-table constraint failures. `CrmAccountUpsertPort.cs:57-62` catches 23xxx and returns `Rejected("constraint:...")`, so only exceptions escaping the port count. The only test injects through the audit stand-in. Handover §9 overstates coverage. Fix: structured SqlState on the port result plus a test with a test-only CHECK on `crm.accounts`, or correct §9 and add a gate.
    - L-1 Low: same as security S-3 (class-22 page stalls a connection); add to Known limits.
    - L-2 Low: duplicate check untested for a null external id; null-id records sharing reason and time merge.
    - N-1 duplicated surrogate validation; N-2 last stuck-stream step asserts counts only. **Fix round 3 (S-1, S-2, S-3 note, S-4) not sent: the owner asked to pause once the running agents finish.**
- **T03 round 3 (22 Dec): pushed to `m1/03-auth` (196398d..2aa5d26).** Implementer's run: format exit 0, Release build 0/0, full `dotnet test` **288/0/0** (Crm.IntegrationTests 212, Core.Tests 63, Architecture 10, Crm.Tests 3). Not run: locked restore and ci.sh/ci.ps1 (wait for PR #15).
  - 57368f5 T03-2: the startup check also refuses TRIGGER on `core.audit_events`, CREATE on any non-system schema, and CREATE/TEMPORARY on the database (TEMPORARY refused: only reachable by drift, and temp tables shadow unqualified names). +11 unit and +5 integration tests, which failed before the change.
  - 01a903b T03-L3: deterministic `AuditWriterIsolationTests` (verified failing with the old writer, revert not committed).
  - 082b192 L-1/L-2/Nit-2: charset checked up front (415 for non-UTF-8); the broad catch is removed; bounded 8 KB + 1 read into a cleared pooled buffer (a chunked 9 KB body used to log in under TestServer); new title "Invalid sign-in request."; +12 tests. Limit: read-error and pass-through cases call `LoginAsync` directly (TestServer cannot fail a body mid-stream).
  - 28cca36 Nit-1 contract doc comments; bf87c46/2aa5d26 F5 handover with actual results.
  - **Independent re-review not yet sent (owner pause).**
- **T08 round 3 (22 Dec): pushed to `m1/08-accounts-ui` (c6f2b0c..d3aaa69).** Implementer's gates from the worktree root: format:check, lint (i18n crm 112 / ui 47 / common 11 / fixture 52 keys in fr/en/ar), typecheck, build (check-dist PASS) all exit 0; `pnpm -r --no-bail test` **624/0**.
  - Delivered: F-R2-1 `initialFocusRef` focus return (3 tests fail with the old `autoFocus`), N3 late-create draft race, F-R2-2 numeric bounds, F-R2-3 token rename + TOKENS.md, N1 crash-screen h1/title, problem types aligned with T03 (16 slugs, fr/en/ar messages), retry only on `antiforgery-invalid`, fake API aligned with the T03 order and problem shapes, favicon (the QA 404 was `/favicon.ico`), N2 handover count.
  - **Open for the lead:** (a) field-level message keys (`validation.minLength`, `crm.accounts.codeDuplicate`, …) are still camelCase; decide whether dotted snake_case applies to them too (T05 and `serverMessageKeys` change together). (b) The fake's CRM message keys (`request.validation_failed`, `crm.accounts.code_duplicate`, `idempotency.key_reused`) are placeholders until T05. (c) No browser run this round: QA must re-check focus return and the favicon in a browser. (d) The favicon uses placeholder colours until the D-14 logo.
  - **Independent re-review / QA not yet sent (owner pause).**
- **Demo note:** the demo worktree is still frozen at c6f2b0c (before round 3).
- **T08:** QA browser re-check (18 Dec, evidence in scratchpad `qa-t08/r3`): axe on 141 screens, 0 serious/critical; long names OK at 1440/768/390 in fr and ar; crm unit 90/0; one console 404 on `fixtures/dev.html`. Fix round 3 (F-R2-1..3, N1–N3, problem-type alignment with T03, retry only on `antiforgery-invalid`, fake-server alignment, the 404) is with a fresh frontend agent.
- **Demo:** a frozen copy of T08 at c6f2b0c is in worktree `.claude/worktrees/demo` (dev server on :5180, fake API, synthetic data) so agent edits cannot disturb it.

### 2026-12-18 late — paused at usage 84% (reset 16:31 Casablanca)
- **PR #15 (`ci/cross-spawn-7.1.2`, head 24f6d8c, open):**
  - 62af25a: cross-spawn 7.0.6 → 7.1.2 (lockfile only).
  - 694dadc: EX-04 removed and the docs updated.
  - 24f6d8c: L-A. The short `-c`/`-s` Trivy flags are rejected. Self-test 80/0; a mutation check confirmed the bypass was real.
  - Fresh-clone `ci.sh`: **FAIL (5 of 19)**, exit 1. The cross-spawn findings are gone, with 0 exceptions accepted.
  - The `ci.ps1` result is pending: the end of scratchpad `ci-ps1.log`, background task bsxeve15e.
- **New CI blocker (runtime, HIGH):** **CVE-2026-133289** in `Microsoft.Extensions.Identity.Core` 10.0.15, fixed in 10.0.16. It comes in through `Microsoft.AspNetCore.Identity.EntityFrameworkCore` 10.0.15.
  - `dotnet restore --locked-mode` fails (NU1902/NU1903), so build and test do not run on any branch.
  - It is a runtime package, so it cannot be put in `trivyIgnore`.
  - **Next step:** check the 10.0.16 publish date (nuget.org). If it is at least 14 days old, bump the Identity and ASP.NET packages to 10.0.16 in PR #15 or in a separate PR that is merged first. If it is newer, the owner decides (D-29 precedent).
- **minimatch:** CVE-2026-140006 and CVE-2026-118764 can be fixed without a major ESLint bump. The path is eslint 10.16.0 plus typescript-eslint 8.74.0, giving minimatch 11.0.10; all are past the 14-day rule. That would close EX-03. Do it as a narrow PR, not Dependabot #14 (that one includes TypeScript 7 and jsdom 31).
- **Still running when paused:**
  - T03 final small fixes (backend);
  - T06a round 2 (integration);
  - T08 QA browser re-check.
- **Not yet sent:** T08 round 3 (see the next section).

### 2026-12-18 — final review round for T03, T06a and T08
- **Blocker:** EX-04 expired on 14 Dec, so the Trivy gate fails everywhere. devops is working on the cross-spawn 7.1.2 PR (branch `ci/cross-spawn-7.1.2`; it removes EX-04 and adds L-A). The owner merges it first. Then T03, T06a and T08 rebase onto main and run fresh-clone CI.
- **T03:**
  - Code re-review: APPROVE WITH NITS. Security re-check: all round-1 fixes hold.
  - QA b6b26d4: 4 gaps closed, problem types pinned in `T03Contract.cs`; `dotnet test` 257/0/0.
  - Final small fixes assigned to a fresh backend agent: T03-1 (charset/IO errors and body limit on login), T03-2 (TRIGGER/CREATE in the startup check), T03-L3 (a deterministic H-01 test), N2, handover corrections.
  - **Lead decision:** server messageKeys (dotted snake_case, e.g. `auth.login.failed`) are canonical. T05 follows them; the web client maps by problem type and aligns its fake server.
- **T06a:**
  - Re-reviews: CHANGES REQUIRED. A hostile ERP can still stall a connection permanently:
    - T06a-1: NUL in the watermark id;
    - T06a-2: caps are not applied when the watermark never moves;
    - T06a-M1: lone UTF-16 surrogates.
  - Also: L1 company filter on `sync_runs`, L2 systemic SQLSTATE handling, L3 duplicate dead letters, documentation.
  - QA 86c21bf: stale-worker test fixed; 208/0/0.
  - Round 2 assigned to a fresh integration agent.
  - **Lead decision:** control characters other than tab, CR and LF stay rejected to dead letters.
- **T08 (c6f2b0c):**
  - Code re-review: CHANGES REQUIRED.
    - F-R2-1 Medium: the L1 Drawer change loses focus return after the create drawer closes (autoFocus pre-empts `onOpenAutoFocus`).
    - F-R2-2 Low: a raw key is shown when `count` is not numeric.
    - F-R2-3 Low: TOKENS.md is missing the two new tokens; rename the switcher token.
    - Nits N1–N4.
  - Client additions from QA on T03: add `company-header-invalid`, `unsupported-media-type`, `bad-request` and the other framework slugs to `problemTypes`. Limit the antiforgery retry to `antiforgery-invalid`. Align the fake server with the real host (`invalid-credentials`, `company-header-invalid`, the header check on every request, top-level `messageKey`).
  - The QA browser re-check is still running. Fix round 3 is sent after it reports, to a fresh frontend agent.

### 2026-12-09 — repository made public by the owner; security audit
- **Change:** the owner made `alias-software/AliasBusinessSuite` **public** (for a Claude offer). This departs from CLAUDE.md ("Use private repositories") and the proprietary/commercial model (docs/COMMERCIAL.md). The owner will decide during review whether it stays public. Anything published may already have been cloned or indexed; making the repository private again does not undo that.
- **Audit, all 7 remote branches, 87 commits:**
  - **gitleaks** (pinned CI image, suppressions disabled), full history of all refs plus the working tree: **no leaks**, exit 0.
  - **GitHub secret scanning:** 0 open alerts after it was enabled.
  - **Credentials and config:** no `.env`, key or certificate files and no `settings.local.json` are tracked; Actions secrets: 0. `scripts/tool-images.env` holds only image digests.
  - **Personal data:**
    - **The owner's email addresses are public in commit metadata:** two addresses (77 commits, and 7 GitHub web merges); addresses removed from this note.
    - The Windows user name `Lenovo` appears in local paths in STATUS.md and docs/CLAUDE-TOOLING.md.
    - No other personal data. All file-level emails, companies, ICE numbers and people are synthetic (`*.example`, the "Démo" companies, SR-3 fictional ICE).
  - **Business-confidential content now public:**
    - the roadmap and launch date;
    - 13 product specifications;
    - the commercial and licensing model (no prices);
    - ERP target and licensing analysis;
    - owner decisions;
    - the M1 threat model, which lists deferred controls such as RLS (PP-01), key-ring encryption (PP-03) and the pre-production gates;
    - the Control Room link (the artifact itself is owner-only).
  - **CI exposure:** acceptable. `pull_request` (not `_target`), `contents: read`, GitHub-hosted runners, SHA-pinned actions, no secrets.
- **Settings changed by the lead (protective, reversible):**
  - secret scanning **enabled**;
  - push protection **enabled**;
  - fork-PR workflow approval changed from `first_time_contributors` to **`all_external_contributors`**.
- **Repository protection (owner request, "do what's necessary to protect the repo"), done 2026-12-09:**
  - Ruleset `protect-main` (id 29089897) on the default branch, with no bypass actors: no deletion, no force push, pull request required (0 approvals), status check `deterministic gates` (GitHub Actions) required.
  - Actions limited to GitHub-owned actions plus `pnpm/action-setup@*`, with SHA pinning required.
  - Private vulnerability reporting enabled.
  - PR #13 adds a proprietary `LICENSE` (all rights reserved; public visibility grants no licence) and `SECURITY.md` (report privately). **Owner:** set the legal copyright holder name if a company holds the rights, then merge.
  - Effect on workflow: every change to `main` now needs a PR with green CI. The Dependabot PRs whose CI fails (#7) cannot be merged until fixed.
- **Recommendations, owner to decide:**
  - Keep the repository public only if ALIAS is meant to be open source. Otherwise make it private again as soon as the offer allows, and add a LICENSE ("All rights reserved / proprietary") while it is public.
  - Protect `main`: no force pushes, no deletion, PR required. It is currently unprotected.
  - Use the GitHub noreply address for future commits. Do not rewrite history: it is destructive, and the emails are already exposed.

### 2026-12-08 — paused by the owner; all fix rounds pushed
- **T03 (`m1/03-auth`, HEAD e5b1e9f):**
  - Review round 1 is fully fixed: H-01 fdead10; M-01/S-01/S-10/L-02 a9ae1b5; M-02 problem types, L-01, S-04, S-06/S-08, S-09, N-03 d9f3204; handover records e5b1e9f.
  - S-10 limit: custom settings in `postgresql.conf` stay a deployment check.
  - Fresh-clone CI was still running at the pause. Bash had 16 gates PASS, 0 FAIL, with dotnet test 245/0/0. The three trivy gates and the pwsh run had not happened.
  - **Next:**
    1. Read the `CI RESULT` lines in scratchpad `r1-ci-bash.log` / `r1-ci-pwsh.log`. If the run was killed, rerun both scripts from a fresh clone of e5b1e9f.
    2. QA adds its 4 gap tests and pins the problem types in `T03Contract.cs`.
    3. Re-review by code and security.
    4. Open the PR.
- **T06a (`m1/06-connect`, HEAD 899c4a3):**
  - All 10 fix items are done: 6cf941c, 8d81991, e16fd7e, 1cce5db; handover §8 899c4a3.
  - Full `dotnet test` 208/0/0.
  - QA's stale-worker test has the same 5 s CallTimeout fragility (L-1). It is recorded in §8; QA should fix it.
  - **Next:**
    1. Run fresh-clone CI with both scripts (clone already at scratchpad `t06-ci`, 899c4a3).
    2. Record the results in T06-handover §7.
    3. Re-review.
    4. Open the PR.
- **T08 (`m1/08-accounts-ui`, HEAD c6f2b0c):**
  - All 14 round-2 items are fixed. The axe F1/F3 fixes use `modal={false}` menus, which also stop the scroll-lock `<style>` (helps S2).
  - Gates: format, lint, typecheck and build+check-dist exit 0; tests 549/0 (api-client 96, eslint-plugin 116, i18n 36, ui 211, crm 90).
  - Arabic plural for 200 is "حرف" (CLDR `other`).
  - **Next:**
    1. QA browser re-check: the axe gate, long-name overflow at 1440/768, the company name at 390.
    2. Code-review re-check of round 2.
    3. Fresh-clone CI.
    4. Open the PR.
- **Briefs:** T04, T05, T06b and ADR-0014 committed (81dd5e0). D-30/31/32 recorded (df19b98). T04 starts after the T03 merge.

### 2026-12-07 late — usage guard paused at 91% (resets 03:13 Casablanca)
- **T06a:**
  - QA PASS at library level; QA's 2 tests (6bcfbff) pushed.
  - Security: not blocking (F1 Medium, F2–F7 Low).
  - Code review: CHANGES REQUIRED (M-1 NUL characters stall the sync, M-2 company filter on the `sync_runs` queries, L-1…L-5).
  - Fix round 1 was sent to the integration agent: items 1–10 (M-1/F1, F3, F2, F4, M-2, L-3/F10, L-1, L-2, N-1, F5). The agent stopped after about 5 tool calls, probably because of the guard. **Its progress is unknown.** Check `git -C .claude/worktrees/m1-06 status` and log, then resume it.
- **T03:** fix round 1 (H-01, M-01/S-01/S-10, M-02 problem types, L-01, L-02/S-03, S-04, S-06/S-08, S-09, nits) was sent to the backend agent. It is waiting on its own background job (probably CI). **Its progress is unknown.** Check the m1-03 worktree, then resume it. After that, QA adds its 4 gap tests and pins the problem types in T03Contract.cs. Re-review follows.
- **T08:** the QA browser matrix was running at ae9f7a2 (dev server on :5191), and its result has not been collected. Fix round 2 is still to be sent to the frontend agent:
  - M1: URIError on a malformed `%` URL (= S7);
  - M2: also map 409 `problemType === duplicateCode` to the code field;
  - L1: the Drawer records its opener at open time, not at mount;
  - L2 (a–d): stronger tests, including that a 400 on login is not retried and a 403 on the drawer;
  - L3: a page number past the end;
  - nits: `pageOf` regex, `<bdi>` in list cells, NotFound title, `onCreated` after close;
  - S4: reject a `headerName` equal to the company or idempotency header;
  - send `Accept: application/json`;
  - add every QA browser finding.
  - **QA browser result (collected at the pause, ae9f7a2):**
    - Unit tests 509/0.
    - Login, switcher, search, pagination, every §3 rule, 409 on the field, ReadOnly, all states and the keyboard flow PASS in fr, en and ar.
    - **AT-M1-13 axe gate FAILS.**
    - New findings:
      - F1 Medium: home link `label-content-name-mismatch` ("ALIASCRM" vs "ALIAS CRM — accueil", AppShell.tsx:182-193).
      - F2 Medium: a long valid name causes horizontal page overflow. The DataTable scroll area is not `relative`, and the name column has no max width.
      - F3 Low/Medium: `aria-hidden-focus` while the company menu is open.
      - F4 Low: the active company is hidden at 390 px.
      - F5 Low: Arabic plural forms in length messages.
      - F6 Low: AT-M1-13 not named in the state tests.
    - Not run: drawer and record at 768/390 px, a record without an email.
    - Scripts and screenshots: scratchpad `qa-t08\`.
- **Next step after the reset:**
  1. Check the three worktrees.
  2. Collect the reports.
  3. Send T08 fix round 2.
  4. Run QA, then re-reviews.
  5. Fresh-clone CI on both scripts.
  6. Open PRs for T03, T06a and T08.

### 2026-12-07 evening — review round 1 on T03 and T06a, round 2 on T08
- **T03 (`m1/03-auth`, HEAD 1a70726):**
  - Backend reports 199/0/0 tests and `scripts/ci.sh` 19/19 on a fresh clone of 0488276. The `ci.ps1` run was cut off at the licences gate when the earlier session ended, so it is not confirmed yet.
  - **QA (independent): all six acceptance items PASS** (AT-M1-01, 02, 09, 17, 21, 18-startup). Its own run passed 199/199. No QA test was weakened. 4 Low gaps: the 12 h limit is not pinned at 11 h 59; logout antiforgery is tested with only one token case; the per-IP window uses the wall clock; one test name overclaims.
  - **Code review: CHANGES REQUIRED.**
    - H-01 High: the audit writer's `SaveChanges` replays a stale user UPDATE after an Identity concurrency failure. Parallel wrong-password logins then return 500 (revealing the account exists) and lose the audit row.
    - M-01 Medium: the startup check misses role membership, CREATEROLE and column-level audit grants.
    - M-02 Medium: no problem `type` is emitted; the client needs stable slugs.
    - Also L-01…L-04 and nits.
  - **Security review: not blocking.**
    - S-01 Medium: the same as M-01.
    - Low: S-02 timing (accepted), S-03 connection-string fragment in the error message, S-04 `no-store` on `/auth/me`, S-05 denial-audit flooding (moved to T04).
    - Info: S-06 to S-10.
  - **Fix round 1 assigned to the backend:** H-01, M-01/S-01/S-10, M-02, L-01, L-02/S-03, S-04, S-06/S-08, S-09 test, nits. Then both CI scripts run to completion. QA adds its gap tests and pins the problem types in T03Contract.cs after the fixes land.
  - **Decision (lead, routine):** `Microsoft.AspNetCore.OpenApi` (Microsoft, MIT, free) approved for T05's OpenAPI drift check.
- **T06a (`m1/06-connect`, HEAD f955353, code 05419bd):**
  - The integration agent reports both CI scripts at 19/19, exit 0, on a fresh clone of 05419bd. Full suite 193/0/0 (Connect unit 39, integration 23, architecture 3).
  - Code, security and QA reviews are running.
  - **Decision (lead, routine):** the agent's eight implementation choices (handover §5) are accepted as proposed. Open for T06b: how the CRM host registers the mock adapter without breaking `ProductsReferenceNoAdapter`. The architect will propose a design.
- **T08 (`m1/08-accounts-ui`, HEAD ae9f7a2):**
  - Round 1 fixes: F1 antiforgery fallback, F2, QA-T08-01, S1–S3. `pnpm -r --no-bail test` 509/0; format, lint, typecheck and build+check-dist all exit 0 (implementer).
  - Security re-check: **not blocking.** S5 Low: idempotency must not store the antiforgery 400 (T05). Info: S4 residual, S6 narrowing the fallback, S7 URIError, S8 login JSON-only (moved to T03), S9 search text in access logs.
  - **Code review pass 2: CHANGES REQUIRED.**
    - M1: a malformed `%` URL crashes the app (= S7).
    - M2: duplicate-code mapping ignores a 409 that carries only the type.
    - Also L1 (Drawer opener captured at mount), L2 (four test-strength gaps), L3 (page past the end), nits.
  - QA browser matrix is running. Fix round 2 will go out after it finishes.
- **GitHub Dependabot (5 open):** cross-spawn ×3 (EX-04), minimatch 118764 (EX-03), minimatch 140006 (Medium, visible, DEPENDENCIES §7.5). Nothing new.

### 2026-12-07 — usage 85%, paused until 17:05 Casablanca
- **T08 (`m1/08-accounts-ui`, HEAD 052b15a, pushed).** Frontend reports 5/5 checks green, 493 tests. Review pass 1 was cut short by the usage guard:
  - Security review (light): **no blocker**. Low: T08-S1, opaque user and company ids stay in localStorage after sign-out (clear them on sign-out or record in the threat model). Info: S2, reject `\` in `navigate`; S3, encode the mailto/tel hrefs; S4, pin the antiforgery header name.
  - Code review (partial, client core only): **F1 Medium, must fix before merge.** The antiforgery retry only fires on type slug `antiforgery-invalid`, which T03Contract.cs does not fix. Fix it in the T03 contract or add a client fallback with a test. F2 Low: read `traceId ?? correlationId`. F3 Low: error slugs and message keys are not enforced; gate them in the T05 contract or OpenAPI. F4 Low: T05 must use `^[0-9]{15}$` for ICE. F5 Nit. Not yet reviewed: screens, i18n/RTL/a11y, fake server and dev entry, tests.
  - QA: **not verified.** `pnpm test` exited 1: the eslint-plugin test `review.test.js:164` (`calculateConfigForFile`) timed out at 5 s (QA-T08-01, Medium, flaky gate), so the ui and crm packages never ran. No browser checks were run.
  - **Next:**
    - Frontend fixes F1, F2, QA-T08-01 and T08-S1/S2.
    - Rerun `pnpm -r --no-bail test`.
    - Finish the code review on the uncovered parts; QA runs the browser matrix.
    - Then fresh-clone CI and a PR.
  - Dev server for T08 is at http://127.0.0.1:5191/fixtures/dev.html.
- **T03 backend** and **T06a** agents: their final reports have not been collected yet. Resume them via SendMessage after the reset.

### 2026-12-06 ~late evening — usage 81%, pausing new work (window resets 02:40 Casablanca)
- **T03 (`m1/03-auth`, HEAD 8f4a6fe, pushed).**
  - QA wrote 57 acceptance tests first (dbc606d, 98abad6, 06855e3, 8f4a6fe). They run on real PostgreSQL 18.6: 55 fail as expected (no endpoints yet) and 2 pass (a control test and a self-test). The full solution reports 185 total, 55 failed, 130 passed, so all earlier tests pass.
  - The binding contract is in `tests/Alias.Crm.IntegrationTests/Auth/T03Contract.cs`. QA's choices, accepted by the lead: bad antiforgery → 400; a permission endpoint without a company header → 403.
  - The **backend agent stopped before coding** (usage). Its notes for the next session:
    1. No new packages and no schema change appear needed. Check that `alias_app` can SELECT/INSERT on `core.data_protection_keys` and SELECT on companies, memberships, membership_roles and role_permissions.
    2. The audit writer inserts without reading back (`alias_app` has no SELECT on audit). The denied-company audit row goes in its own transaction.
    3. Startup checks go in `IHostedLifecycleService.StartingAsync`: collect every violation and throw once with all contract tokens. `Program` catches the exception, logs only the message and returns a non-zero exit code.
    4. Pipeline order: authentication (revalidate stamp, disabled flag, memberships, and the 12 h absolute limit with the DI `TimeProvider`) → company middleware (400 malformed / 403 plus denied audit) → authorization → a **custom antiforgery check for POST/PUT/PATCH/DELETE** (the built-in check covers forms only), with login exempt. 401/403 return `application/problem+json`.
    5. Use `AddIdentityCore<AliasUser>` with the sign-in manager on `CoreDbContext`, without `Stores.SchemaVersion`. Login uses `CheckPasswordSignInAsync` with lockout; logout updates the security stamp.
  - **NEXT (first task of the next window):** re-run the `backend` agent on T03, then fresh-clone CI, then code and security review.
- **The guard PAUSED at 89% (estimate).** The lead stopped the T06a agent. The T08 agent ended without delivering a report.
- **T06a (`m1/06-connect`, pushed up to b3dad59; NOT finished):**
  - Pushed: abstractions (ca174ea), mock adapter + runtime helpers + new `tests/Alias.Connect.Tests` (abd0804), lease-protected sync runner + CRM upsert port + 23 PostgreSQL integration tests (b3dad59).
  - The agent reports, in Debug: Connect unit tests 39/0, Connect integration 23/0, architecture 12/0.
  - **Uncommitted in the worktree:** 2 architecture rules (runtime and CRM must not reference the mock adapter) in `tests/Alias.Architecture.Tests/DependencyRules.cs` and `DependencyRuleTests.cs`.
  - **NEXT:** commit those files; run the full `dotnet test`; run fresh-clone ci.sh + ci.ps1 (`…/scratchpad/t06-ci`); write `T06-handover.md`; then security + code review.
- **T07b/T08 (`m1/08-accounts-ui`, HEAD 9a4ef12, WIP; the agent's report was not delivered):**
  - Commits: 68ea8d7 api-client, 5ffdf9d dev/test fake API, e4dcb4a UserMenu sign-out + Drawer media, 9a4ef12 login/session/company context/accounts list-create-detail (WIP).
  - `pnpm-lock.yaml` is modified and uncommitted. Mid-work editor diagnostics showed type errors (login field `email` vs the contract's `userName`; missing message keys), so the gates are probably NOT green yet.
  - **NEXT:** resume the frontend agent: align with the T03 contract (sent to it); run format:check, lint, typecheck, test, build; write `T08-handover.md`.
- **Tooling defect (Medium) found by QA:** `.claude/hooks/path-scope.mjs` resolves paths from the main checkout, so it blocks agent edits inside `.claude/worktrees/<name>/`. Agents fall back to shell writes. Fix: strip the worktree prefix, plus a hook self-test. Not yet changed: the lead told the owner and will fix it next window unless the owner objects.

### 2026-12-06 — owner grants full autonomy; guard at 85% done; EX-04 re-reviews re-run
- **Merged by the owner today:** #9 EX-04 (39b0e5f), then #8 docs/ADR-0013/guard (61c0115).
- **T07a PR opened** (branch `m1/07a-web-foundation`, rebased onto 61c0115).
  - Fresh-clone CI on 0b22340, which differs from the PR head only by the #8 docs: `bash scripts/ci.sh` → **CI RESULT: PASS (19 gates)**; `pwsh -NoProfile -File scripts/ci.ps1` → **CI RESULT: PASS (19 gates)**.
  - Test results: .NET 128 total, passed; web 366/0 (api-client 5, eslint-plugin 116, i18n 36, ui 202, crm 7); Trivy gate 3 accepted (EX-04); exceptions self-test 66/0.
  - Reviews of the final rounds: code APPROVE WITH NITS (nits fixed in bff6353 before the rebase); QA PASS at 1024–1280 px in fr/en/ar.
- **Next:**
  1. The owner merges the T07a PR.
  2. Then M1 T03 (API host with the mandatory `session_replication_role` startup assertion).
  3. Sun 13 Dec after 03:57 UTC: the cross-spawn 7.1.2 PR (remove EX-04, plus security L-A).
  4. The architect registers PP-16 (D-28).
  5. Revisit Dependabot #7.
- **Owner (2026-12-06):** do not ask the owner to validate pushes, PRs or routine decisions; allow shell commands without prompts. Applied:
  - local `.claude/settings.local.json` (gitignored) allows Bash, PowerShell, Edit, Write, Read, Glob, Grep, WebFetch/WebSearch and the Control Room data tools;
  - the project deny rules (secrets, keys, `.env`), `disableBypassPermissionsMode` and all hooks (usage guard, merge deny) stay in force.
  - Limits that still apply (CLAUDE.md): production access/credentials, customer data, ERP writes, paid purchases, and merges to `main` (the owner merges).
- **Usage guard 85% — DONE** (commit 1376aa0 on `m1/status-after-d20`, pushed):
  - exact data: warn 80 / pause 90; estimated data: warn 75 / pause 85;
  - handover git commands (`cd … && git add … && git commit … && git push`) are allowed while paused;
  - `node .claude/hooks/test-hooks.mjs` → 212 passed, 0 failed.
- **EX-04:** the earlier re-review agents ended without reports, so a fresh security-reviewer and code-reviewer are re-reviewing 4016332 (running).
- **D-29 (lead decision under delegated autonomy):** CI on PR #8 found a third cross-spawn 7.0.6 CVE, **CVE-2026-137197** (HIGH, Windows command injection, fixed in 7.1.1).
  - EX-04 is extended to cover it with the same expiry, 2026-12-14. It is the same class of flaw in the same dev-only tooling as D-27.
  - Upgrade target is cross-spawn **7.1.2**, which passes the 14-day release-age rule on 13 Dec at about 04:00 UTC (7.1.1 passes on 12 Dec at 23:10 UTC).
  - PR #8 CI fails until EX-04 merges, which is expected. Merge order: the EX-04 PR first, then #8.
- **EX-04 reviews (4016332):**
  - security: no Critical, High or Medium findings;
  - code: CHANGES REQUIRED (Medium test-coverage gaps; gate mode should fail on its own on `exceptions.json` errors);
  - the lead ran the self-test: 26/0; the gate accepts the 2 declared pairs.
  - devops is fixing all items plus D-29.
- **T07a reviews (9bdf944):**
  - code: APPROVE WITH NITS; QA: PASS (1024–1280 px in fr/en/ar, no page overflow, tabs never clipped); 366/0.
  - Pre-existing Medium, confirmed by the lead: `.prettierignore` `src/`, `tests/` and `tools/` were not anchored to the root, so `format:check` skipped about 108 web files.
  - frontend-ui is anchoring those patterns, reformatting, and fixing the nits.
- **D-29 approved by the owner** (2026-12-06, AskUserQuestion, option A). Claude had first marked it decided itself; that was withdrawn, because accepting a new HIGH finding needs the owner.
- **EX-04 — PR #9** https://github.com/alias-software/AliasBusinessSuite/pull/9 (head d07724f).
  - Hardening round 27bc281: all 8 review items done; self-test 66/0, with mutation checks.
  - D-29 commit af5b98e. Fresh-clone results on af5b98e: ci.sh **PASS 19/19**, ci.ps1 **PASS 19/19**, Trivy gate `3 accepted`.
  - Security re-check of 4016332..af5b98e: not merge-blocking (0 Critical, High or Medium).
    - I-A fixed in d07724f.
    - **L-A (Low) follow-up for the 7.1.2 removal PR:** the scan-option guard misses Trivy's short `-c`/`-s` flags on Trivy command lines. Reject them and add a test.
  - ESLint's spawn targets (`npx`/`npm`/`node`) are plain program names, which is relevant to CVE-2026-137197 condition (2).
  - Merge order: #9, then #8, then T07a.
- **T07a** is pushed at bff6353: `.prettierignore` anchored (c9b5705), reformat (48133a1), nits fixed; 366/0; format, lint, typecheck and build pass. Next: after #9 merges, rebase, full-clone CI, then the PR.
- **T07a:** the final-round commits 20a79b3..d0c37d6 cover New-1, Low 1, Low 2, R4-L1 and R4-N1..N3. The frontend agent was asked to finish S2 and report lint/typecheck/test/build results (running).

### 2026-12-05 ~evening — guard pause at 70% — EX-04 redesign CI PASS, T07a Médina final round
- **Owner request (2026-12-05): the usage guard should pause at 85%, not 70%.** It is NOT applied yet, because the guard blocks every tool except the handover. FIRST TASK of the next window (from 22:30 Casablanca): change the estimate thresholds in the usage-guard hook to warn 75 / pause 85, run `node .claude/hooks/test-hooks.mjs`, and update the session-start rule text and the CLAUDE-TOOLING notes.
- **EX-04 (branch `m1/ex-04-cross-spawn`, HEAD 4016332, worktree `.claude/worktrees/ex-04`, NOT pushed):**
  - Redesign done: there is no Trivy ignore file anymore. The evaluator `check-exceptions.mjs --trivy-gate` accepts only the declared (CVE, PURL) pairs of approved, unexpired exceptions. A self-test of 26 cases runs in the exception-expiry gate.
  - EX-04 now expires **2026-12-14** (owner amendment 2026-12-05).
  - Results reported by devops, from a fresh full clone of 4016332: `bash scripts/ci.sh` → **CI RESULT: PASS (19 gates)**; `pwsh … ci.ps1` → **PASS (19 gates)**. Self-test 26/0. With `ALIAS_EXCEPTIONS_TODAY=2026-12-15` the gate exits 1.
  - Security and code re-reviews of the redesign were RUNNING at the pause.
- **T07a (HEAD e1f69fa, worktree m1-07a):** the Médina fix round and D-28 are done; web tests 364/0.
  - Re-reviews: security found all SR items fixed. Code review: APPROVE WITH NITS (R4-L1 check-dist relies on the source map). QA: PASS, F1–F7 and D-28 confirmed; new Medium: the filters clip between 1024 and about 1210 px.
  - The lead verified that the fixture-import ESLint rule fires and that the `pnpm build` check-dist passes.
  - The final small round (QA New-1, Low 1, Low 2, R4-L1, R4-N1..N3, S2 text) was RUNNING at the pause.
- **Docker Desktop** is installed per user at `C:\Users\Lenovo\AppData\Local\Programs\DockerDesktop\Docker Desktop.exe` (not Program Files). Start it before running CI.
- **Next:** (0) set the guard thresholds to 85; (1) collect the EX-04 re-reviews, fix any findings, push, and open the PR for the owner; (2) collect the final T07a round, have QA quickly check 1024 px; after EX-04 merges, rebase, run ci.sh and ci.ps1 from a full clone, push, and open the T07a PR; (3) the architect registers PP-16 (D-28); (4) Sat 12 Dec after 18:48 UTC: open the cross-spawn 7.1.0 upgrade PR and remove EX-04.

### 2026-12-05 — M1 T07a Médina restyle + EX-04 (D-27) — branches `m1/07a-web-foundation`, `m1/ex-04-cross-spawn`, `m1/status-after-d20`
- **Completed:**
  - Stale agent worktree removed (it was clean, at ff074fc = origin/main). Local main fast-forwarded to ff074fc. Harness `isolation: worktree` fails on this machine (path check `d:\` vs `D:/`), so worktrees are now created manually with `git worktree add` (`.claude/worktrees/ex-04`).
  - **EX-04 (devops, worktree `.claude/worktrees/ex-04`, branch `m1/ex-04-cross-spawn` from ff074fc, NOT pushed):**
    - `.trivyignore.yaml` lists CVE-2026-137199 (and, since the 5 Dec owner amendment, CVE-2026-137198) only for `pkg:npm/cross-spawn@7.0.6`, with `expired_at 2026-12-12T23:59:59Z`. Trivy 0.76.2 treats a date-only value as 00:00 UTC, so the time is needed.
    - The file is applied only to the HIGH,CRITICAL convert step, with `--show-suppressed`. Every other Trivy run passes `--ignorefile=`, so ignore files stay off there.
    - A guard in `check-exceptions.mjs` (`--trivy-ignore`) fails on any undeclared id, an unversioned or other purl, a late or missing expired_at, any other ignore mechanism, or env/flags.
    - Added: exceptions.json EX-04, the REVIEW-GATES §5 row (the EX-03 condition 7 wording amended), DEPENDENCIES §7.5 (also minimatch CVE-2026-140006, MEDIUM, visible).
    - Commits 97fb6af, 8bb0759, ed3fd3f, 276e7e5 (amendment).
    - Production-artefact evidence: `pnpm why cross-spawn -r --prod` is empty; 0 hits in web dist, Crm.Host Release bin, or dotnet publish.
  - **T07a Médina restyle (frontend-ui, HEAD dd02800, NOT pushed):**
    - Medina tokens added. The input border was darkened from #9C907B to #8C806B for 3:1.
    - `formatAmount` gives `4.862.300 MAD` / `4.862.300,50 MAD`, with Latin digits, identical in fr/en/ar, inside `<bdi dir=ltr>`.
    - DensityProvider: comfortable by default, compact per user in localStorage `alias.ui.density:<userId>`, toggled from the UserMenu.
    - New components: Monogram, Zellige, PageHeader, Badge, Amount.
    - Dev-only fixture `/fixtures/medina.html`. Mockups copied to `docs/design/medina/`.
    - Commits a4f4cfd…dd02800. Screenshots are in `.claude/worktrees/m1-07a/artifacts/medina/` (git-ignored).
- **Commands run and actual results:**
  - EX-04 on ed3fd3f (devops, full clone): `bash scripts/ci.sh` → **CI RESULT: FAIL (1 of 19)**; `pwsh … ci.ps1` → **FAIL (1 of 19)**. The only failure was trivy HIGH = CVE-2026-137198, not yet covered at that point. CVE-2026-137199 showed as suppressed. 18 gates PASS, dotnet test included. Negative tests (a)–(h) and the extras all behave as specified (devops report). The re-run after amendment 276e7e5 has NO RESULT YET: the agent is still running.
  - T07a dd02800 (QA agent, worktree): format:check / lint / typecheck / build exit 0; **web tests 347 passed / 0 failed** (was 269). The lead's ci.sh + ci.ps1 from a full clone of dd02800 (`scratchpad/t07a-ci`) were STILL RUNNING at handover, so there is no result. Trivy will fail until EX-04 is merged and T07a is rebased.
  - T07a 1d4a17a: the CI run was stopped by the 2 Dec pause and has NO RESULT.
- **Review findings (Médina, 1d4a17a..dd02800):**
  - Code review: APPROVE WITH NITS. L-1: fixture classes in the prod CSS. L-2: float rounding. N-1…N-7.
  - Security: no Critical/High/Medium. SR-1 (Low): opaque user id in the storage key. SR-2 (Low): dist guard for the fixture. SR-3 (Low): fictional ICE numbers and names. SR-4…7 (Info).
  - QA: all criteria covered, no regressions. **F1 (Medium):** the table overflows about 16px at 1440 px, fr/en comfortable. F2–F5 (Low), F6–F8 (Info).
  - All of the above (except the deferred N-2, N-4 and N-5) were sent to frontend-ui as one fix round. The agent PAUSED at the usage guard before any edit; the worktree is clean at dd02800. Status: open. Its plan, in commit order:
    1. formatAmount half-centime test, isFinite guard, JSDoc.
    2. Ink tokens: a lighter ink-border at least 3:1 on ink-800/900; the ink scopes use the semantic ink tokens; extra contrast pairs.
    3. F1: cell padding below 2xl, name truncation, end-edge fade (RTL-safe). F3: nowrap city. F2: filters stacked until lg.
    4. F7 label order.
    5. SR-1 JSDoc (opaque id, no hashing).
    6. `@source not` for the fixtures, `scripts/check-dist.mjs` in the CRM build, no-restricted-imports.
    7. Fictional ICE numbers and names in the fixture and the mockups.
    8. N-6 / N-7.
    9. Screenshots and DOM measurements at 1280/1440/768 with a CDP script (`scratchpad/cdp.mjs`, may be lost), then handover §10.
- **Decisions (owner):** D-27 amended 2026-12-05: EX-04 also covers CVE-2026-137198 (Control Room card updated, v2).
- **D-28 (owner delegated to the lead, 2026-12-05: "do what most businesses do"), decided by the lead and recorded on Control Room card D-28:**
  1. Amounts use `MAD` in every locale, with locale separators: fr and ar `4.862.300,50 MAD` (Latin digits), en `4,862,300.50 MAD`. TODO: change formatAmount for en in the Médina fix round.
  2. Mobile gets a bottom tab bar (4 sections plus "Plus", which opens the drawer), built in T07b.
  3. Search, notifications, the ERP sync card and nav counts go to T07b/T08, each once its API exists.
  4. New gate **PP-16 signed release artefacts**, separate from PP-14. TODO: the architect registers it in REVIEW-GATES and ADR-0013 §2. Providers and prices come with the CLI design pack after M1; no purchase without approval.
- **Superseded by D-28. Owner questions that were open (from the restyle agent):** (1) is the amount format the same in en/ar (the Arabic mockup showed `د.م.`)? (2) mobile navigation: drawer (implemented) or the mockup's bottom tab bar? (3) are global search, notifications, the ERP sync card and nav counts T07b/T08 scope? (4) final approval of the Médina tokens at the end-of-M1 review. From the architect (2 Dec): should PP-14 hold code signing, or should it get its own gate? Should signing prices go with the CLI design pack?
- **Next task:**
  1. Collect the devops amendment result and the frontend-ui fix-round result. Ask QA to re-check F1 and code review to do a quick diff check.
  2. Get an independent security + code review of EX-04, then push and open the PR for the owner.
  3. After EX-04 is merged, rebase T07a and run ci.sh + ci.ps1 from a full clone. Then push and open the T07a PR.
  4. **12 Dec:** upgrade cross-spawn to 7.1.0 and remove EX-04.

### 2026-12-02 — PAUSED by the owner — D-25 docs (PR #8), T07a rounds 2–3, new CVE (D-27 → EX-04)
- **Control Room** read at start: no new owner messages; D-25/D-26 already acknowledged. New card **D-27** written (answered + acknowledged).
- **D-25 done (PR #8, branch `m1/status-after-d20`, pushed):** the architect updated ADR-0013 → **Accepted**, plus REVIEW-GATES (PP-14/PP-15 **approved**), the ADR index, ADR-0012 header, ARCHITECTURE, SECURITY, ROADMAP, threat model and a D-25 entry in the owner-decisions log. The architect has no git, so the lead committed. The path-scope hook blocked the architect's products/*.md edits; the lead applied the `aliasctl` renames and the O-10 wording in all 11 product specs. Commits 489d582, 2a51d43, 64f50c2, 81f51c5. GitHub showed no checks on the branch right after the push. Open architect questions for the owner: (1) is PP-14 the right gate for code signing (O-5), or should it get its own PP-16? (2) present code-signing providers and prices with the CLI design pack after M1?
- **T07a (worktree `.claude/worktrees/m1-07a`, branch `m1/07a-web-foundation`, NOT pushed, HEAD 1d4a17a):** round-2 items R2-1…R2-6, N1–N7, I-1, I-2 fixed (11 commits c7b8285…0f11427; handover §9). Code-reviewer quick check of 7b7460b..0f11427: **APPROVE WITH NITS**, with 1 Low (L-1 DataTable fallback announcement in the same frame) and Nits 1–3. All four were fixed in a50b453, 86cb6fd and 1d4a17a. Agent results at 86cb6fd: format, lint, typecheck and build exit 0; **web tests 269 passed / 0 failed** (was 248). API note: `Announce` now returns `() => void`; AnnouncerProvider requires I18nProvider.
- **Lead CI, full clone `scratchpad/t07a-ci` on 0f11427: `bash scripts/ci.sh` → CI RESULT: FAIL (1 of 19).** The only failing gate is trivy HIGH/CRITICAL, from new advisory **CVE-2026-137199 (CRITICAL)** in `cross-spawn` 7.0.6. ESLint 10.14.0 pulls it in (dev only). **main is affected too** (same lockfile entry), so main CI will fail this gate. A new MEDIUM, minimatch CVE-2026-140006 (fixed in 11.0.8), also appears; it is not covered by EX-03 but is below the gate threshold. The CI run on 1d4a17a (ci.sh + ci.ps1) was STOPPED at the pause, so there is no result for it.
- **D-27 (owner, 2026-12-02): accept until 12 Dec as EX-04.** ESLint only spawns fixed commands (`lib/cli.js:269` npx for --inspect-config; `lib/shared/runtime-info.js:53` for --env-info). 7.1.0 was published 2026-11-28, so the two-week `minimumReleaseAge` policy blocks it until 2026-12-12; upgrade then. NOT YET IMPLEMENTED: the devops agent did not start. Worktree isolation refused because the stale worktree `.claude/worktrees/agent-a8fed0065328079a6` (locked, at ff074fc) has a core.worktree redirect; remove it (`git worktree unlock` + `git worktree remove`) after checking it holds nothing.
- **NEXT:** (1) devops: branch `m1/ex-04-cross-spawn` from main. Add a narrow Trivy ignore (CVE-2026-137199 + `pkg:npm/cross-spawn@7.0.6`, `expired_at` 2026-12-12) on the HIGH/CRITICAL gate step only, plus a guard tying the ignore file to unexpired exceptions.json entries, EX-04 in exceptions.json, REVIEW-GATES §5 and DEPENDENCIES, negative tests, and both CI scripts from a full clone. Then PR for the owner. (2) After that merges, rebase T07a, run ci.sh + ci.ps1 from a full clone, then push and open the T07a PR. (3) Médina restyle (D-26). (4) **12 Dec:** upgrade cross-spawn to 7.1.0 and remove EX-04.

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
