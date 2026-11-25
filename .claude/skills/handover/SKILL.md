---
name: handover
description: Use at the end of every working session, milestone task or before context runs out, to update STATUS.md with a truthful handover (actual commands and results, findings, decisions, blockers, next task) so the next Claude Code session can continue.
---

# ALIAS handover

1. Gather facts, do not recall them from memory:
   - `git branch --show-current`, `git status --short`, `git log --oneline -15`, `git diff --stat <base>...HEAD`
   - The exact verification commands you ran this session and their real summary lines (pass/fail/skip counts, scanner finding counts). If a check was not run, write `NOT RUN` and why.
2. Update STATUS.md:
   - Top block "Current state": status line, current milestone, branch, next task, blockers.
   - Prepend a new handover entry using the template below (newest first).
   - Update "Open decisions" — remove answered ones (link to the ADR/decision), add new ones.
3. If STATUS.md exceeds ~300 lines, move the oldest handover entries to docs/status/HISTORY.md.
4. Never write "done", "passing" or "verified" without the command output that proves it. Partial work is reported as partial.

## Handover entry template
```
### <YYYY-MM-DD> — <milestone/task id> — <branch>
- Completed: ...
- Files changed: ... (or `git diff --stat` summary)
- Commands run and actual results:
  - `<command>` → <real result line>
- Review findings (code / security / QA): <ids, severity, status: open|fixed|accepted-exception>
- Decisions made (and by whom): ...
- Blockers: ...
- Known issues / limitations: ...
- Next task: ...
```
