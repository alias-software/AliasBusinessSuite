---
name: review-gate
description: Use after an implementation task is complete and before merging a branch. Runs the mandatory ALIAS review gate - deterministic checks, then code-reviewer, security-reviewer and qa subagents in separate contexts - and records findings and actual results.
---

# ALIAS review gate

The implementing agent never reviews its own work. The lead (main session) orchestrates.

1. Deterministic checks first (see docs/REVIEW-GATES.md for the current list): build, format/lint, typecheck, unit + integration tests, migration test, secret scan, SAST, dependency/container scan. Capture each command and its real result. A check that could not run is `NOT RUN` with the reason, which itself blocks merge unless an approved exception exists.
2. Launch in parallel, each in its own context, giving the branch, base (`main...HEAD`), task id and acceptance tests:
   - `code-reviewer` subagent
   - `security-reviewer` subagent
   - `qa` subagent (verifies acceptance-test coverage and runs the suites)
   - `performance` subagent only when the change touches queries, list endpoints, connectors or bundles.
3. Triage findings with superpowers:receiving-code-review discipline (verify each claim; do not accept or reject blindly). Assign fixes to the implementing agent, then request re-review of the fixed findings from the same reviewer type.
4. Gate rule: merge is blocked by any open Critical/High security finding, any CHANGES REQUIRED verdict, or any failed/not-run mandatory check. Medium/Low may be deferred only with an issue/STATUS.md entry.
5. Record in STATUS.md via the `handover` skill: findings (id, severity, status), commands and results.
6. Human approval is still required for merge to main, releases, production access and high-risk changes. Subagent review is not an independent human audit.
