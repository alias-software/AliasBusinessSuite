# Claude Code tooling for ALIAS

Claude Code is the sole AI development environment. This file records what is configured, what is proposed, and why.

## 1. Configured now (project scope, committed with the repo)

### Subagents — `.claude/agents/`
| Agent | Role | Tools (verified 2026-11-25) | Model |
|---|---|---|---|
| architect | ADRs, design packs; Markdown under docs/ only | Read, Grep, Glob, Write, Edit, WebFetch, WebSearch | opus |
| backend | ASP.NET Core domain/API | Read, Grep, Glob, Edit, Write, Bash, PowerShell | inherit |
| frontend-ui | React/Tailwind UI, design system, i18n/RTL, a11y | Read, Grep, Glob, Edit, Write, Bash, PowerShell | inherit |
| integration | Connect adapters, sync, retries | Read, Grep, Glob, Edit, Write, Bash, PowerShell | inherit |
| database | single owner of migrations, schema, seed | Read, Grep, Glob, Edit, Write, Bash, PowerShell | inherit |
| security-reviewer | independent security review, **no write tools** | Read, Grep, Glob, Bash | opus |
| code-reviewer | independent code review, **no write tools** | Read, Grep, Glob, Bash | opus |
| qa | tests only, runs suites | Read, Grep, Glob, Edit, Write, Bash, PowerShell | inherit |
| performance | perf review/tests (writes only under tests/performance, docs/performance) | Read, Grep, Glob, Bash, Edit, Write | inherit |
| devops | CI, Docker, packaging; never production | Read, Grep, Glob, Edit, Write, Bash, PowerShell | inherit |
| docs-writer | STATUS.md and docs; Markdown only | Read, Grep, Glob, Edit, Write, Bash | sonnet |

Verification method: each agent was started headless (`claude -p … --agent <name>`) and asked to list its tools without calling any; every list matched its frontmatter, and no MCP tools (e.g. the unrelated user-level `Exceed` server) were exposed. This is the agent's self-report of its tool definitions.

### Technical enforcement of read-only and write scopes (D-03 condition, 2026-11-25)
Instructions alone are not relied on. Two hooks enforce scope, attached **twice** for defence in depth:
1. in each agent's frontmatter (`hooks:`), and
2. in `.claude/settings.json` in `auto` mode, keyed on the `agent_type` field Claude Code passes to hooks for subagent tool calls — this backstop works even when a running session still holds older agent definitions.

| Agent | Bash | Edit/Write |
|---|---|---|
| code-reviewer, security-reviewer | `readonly-shell.mjs` allow-list (no Edit/Write tools at all) | — |
| docs-writer | `readonly-shell.mjs` | `path-scope.mjs docs` — Markdown only, never `.claude/` |
| performance | `readonly-shell.mjs` | `path-scope.mjs performance` — `tests/performance/`, `docs/performance/` |
| architect | (no Bash) | `path-scope.mjs architect` — `docs/**/*.md` |
| qa | unrestricted (runs suites) | `path-scope.mjs qa` — `tests/`, `web/**/(e2e|tests|__tests__)/`, `*.test.*`/`*.spec.*`, `docs/qa/` |
| backend, frontend-ui, integration, database, devops | project guards only | project guards only |

`readonly-shell.mjs` is allow-list based and fails closed: read-only utilities (`cd`, `ls`, `cat`, `grep`, `find` without `-delete/-exec`, `sed -n` only…), read-only git subcommands (no `-c`, no `--output`, no checkout/commit/branch creation), `dotnet build/test/restore`, `pnpm/npm lint|typecheck|test|build|audit`, Playwright test, the hook self-test, read-only GitHub queries (`gh api` GET to relative REST paths, `gh pr|run view|list|diff|checks`, `git ls-remote` to https remotes), and `docker info|ps|images|version`. Since 2026-11-28 reviewers can no longer run `docker run` or text tools that can execute programs or write files (env, sed, rg, tree, uniq, sort, less/more, date): scanner runs are done by the lead and CI, and reviewers use the Read/Grep tools. It denies file redirection (except `/dev/null` and fd duplication), command/process substitution, nested shells, interpreters, `xargs`, `tee`, and anything not listed.

Verified 2026-11-25:
- Unit level: `node .claude/hooks/test-hooks.mjs` → **114 passed, 0 failed**.
- Live, fresh process, main-thread agent (`claude -p --agent <probe>` with edits auto-accepted so only hooks could block): Write to `src/` **blocked** by path-scope; `echo … > src/…` **blocked** by readonly-shell; in-scope write and `git status` allowed.
- Live, fresh process, **subagent dispatched via the Agent tool**: same three results; hook input confirmed to carry `agent_type`.
- Finding from the `code-reviewer` agent: in the session where the hooks were added, a subagent dispatched from that same session was **not** restricted (stale agent definitions; `cd … && git status` passed). Fixed by the `auto` backstop in settings.json and by restarting Claude Code. Real reviewer agents also refused to run write probes on instruction, as intended.
- Residual: an agent at the main-thread level (the lead) is not restricted by these hooks; the lead relies on project guards and human approval prompts.

### Skills — `.claude/skills/`
| Skill | Use |
|---|---|
| `feature-design` | design pack required by every products/*.md before coding |
| `adr` | create/supersede ADRs |
| `review-gate` | run deterministic gates + code/security/QA reviewers in separate contexts |
| `handover` | truthful STATUS.md update at the end of every session |

Also available at user level: superpowers (brainstorming, writing-plans, TDD, subagent-driven-development, worktrees, verification-before-completion, receiving-code-review), ui-ux-pro-max, built-in `/code-review` and `/security-review`.

### Hooks — `.claude/settings.json` → `.claude/hooks/`
| Hook | Event | Behaviour |
|---|---|---|
| `session-context.mjs` | SessionStart | injects the top of STATUS.md so every session resumes from the handover |
| `guard-files.mjs` | PreToolUse Edit/Write/MultiEdit/NotebookEdit | **blocks** writes to secret/key files, secret-looking content (private keys, common token formats, literal connection-string passwords other than obvious local-dev placeholders) edits to **committed** migrations, and writes to Git settings and hooks (everything under `.git`) |
| `guard-commands.mjs` | PreToolUse Bash/PowerShell | **denies** bypass-permissions, `--no-verify`, piping downloads into a shell, root/home recursive delete, disk formatting, **merging PRs** (`gh pr merge` in any option order, merge API, GraphQL merge mutations; owner only, D-08); **asks** for every `gh` command outside a short list of routine ones, and for `gh api` calls that can write; **asks** the human for any push outside the allow-list (silent only: `git [-C dir] push origin <branch>` with -q, -u or -v, for a branch other than main/master/HEAD, alone in its call, and only when every push URL git resolves for origin is this project's repository, owner 2026-12-22; detection is broad (any command naming git and push/send-pack), approval is one anchored pattern; a force push is silent only with both `--force-with-lease` and `--force-if-includes`, to an agent branch such as m1/; everything else asks: any other force push, tags, bare push, URL/path destinations, refs/ or heads/ refs, `:`/`+` refspecs, other flags, global options such as -c/-P/--git-dir, quoting, environment variables, any other command in the same call), remote changes and `git config` writes to remote/url/branch/push/include/credential/http/alias/core.sshCommand/hooksPath, reset --hard, git clean, destructive SQL, DB drop, package publishing, global installs, destructive docker commands, production-looking DB hosts. Limit: it matches text, so it stops mistakes and ordinary spellings, not a command hidden on purpose |
| `readonly-shell.mjs auto` | PreToolUse Bash/PowerShell | read-only allow-list for reviewer/docs/performance agents (see above) |
| `path-scope.mjs auto` | PreToolUse Edit/Write/MultiEdit/NotebookEdit | write-scope per agent type (see above) |
| `guard-context7.mjs` | PreToolUse `mcp__.*context7.*` | Context7 may receive only short library names/ids/topics: denies code-like text, multi-line text, > 200 chars, credentials, emails, 15-digit identifiers |

Self-test: `node .claude/hooks/test-hooks.mjs` (122 cases; 122 passed on 2026-11-25). Limitations: hooks inspect Edit/Write tool input, so files written through shell commands are covered only by gitleaks in CI; guard-commands matches anywhere in the command text, so long prose prompts for `claude -p` should be passed via a file on stdin; pipeline-style deletes are not caught (accepted, see STATUS.md N1/N2).

### Settings — `.claude/settings.json`
- `disableBypassPermissionsMode: "disable"` for this project.
- Allow-list for read-only git and standard build/test commands; deny-list for reading secret files and credential stores.
- No Claude Code user-level settings were changed. Machine-level installs (owner-approved): typescript-language-server + typescript (npm, %APPDATA%
pm), csharp-ls (dotnet global tool), gh (winget, user scope).

## 2. Installed tools (D-03 / D-08 approved 2026-11-25)

Version rule: exact versions, at least two weeks old on the install date (newer releases skipped: @playwright/mcp 0.0.86, typescript-language-server 6.1.0, csharp-ls 0.29.0, gh 2.104/2.105).

| Tool | Version / pin | Scope | Provenance & licence | Verification (2026-11-25) |
|---|---|---|---|---|
| `security-guidance` plugin | 2.0.21 (claude-plugins-official, marketplace refreshed 2026-11-25) | project (`enabledPlugins`) | Anthropic official marketplace; Apache-2.0 | installed; hooks load at next session start (installs the Claude Agent SDK via pip on first start; sends diffs to the Anthropic API using the owner's Claude sign-in) — **confirm at next session** |
| `frontend-design` plugin | 1.1.1 | project | Anthropic; Apache-2.0 | installed; skill available next session |
| `typescript-lsp` plugin | 1.0.0 | project | Anthropic; Apache-2.0 | installed |
| `typescript-language-server` + `typescript` | 6.0.3 + 6.0.3 | **global** npm, prefix `%APPDATA%\npm` (already on PATH; npm's default global prefix `C:\ProgramData\npm` is not on PATH, so it was not used and no PATH/npm config was changed) | npm; Apache-2.0; maintainers from typescript-language-server org / Microsoft | `--version` 6.0.3; LSP `initialize` answered with full capabilities |
| `csharp-lsp` plugin | 1.0.0 | project | Anthropic; Apache-2.0 | installed |
| `csharp-ls` | 0.28.0 | **global** dotnet tool | NuGet, razzmatazz/csharp-language-server; MIT | `--version` 0.28.0; LSP `initialize` answered (24 capabilities) |
| `context7` plugin (hosted MCP) | no version (hosted service at mcp.context7.com) | project | Anthropic marketplace entry, Upstash service; config only, no code | installed; **needs one-time sign-in via `/mcp`**; guarded by `guard-context7.mjs` |
| Playwright MCP | `@playwright/mcp@0.0.85` (reports Playwright 1.66.0-alpha-2026-11-09) | project `.mcp.json` | npm, microsoft/playwright-mcp; Apache-2.0 | started over stdio, `initialize` + `tools/list` OK (25 tools); uses installed **Edge**, `--headless --isolated`, `--allowed-origins` localhost/127.0.0.1 only; output in `.playwright-mcp/` (git-ignored). **Needs one-time project approval** in an interactive session. Page navigation tested in M1 against the local app |
| GitHub CLI `gh` | 2.103.3 (2026-10-26) | user (winget `--scope user`; added to user PATH by winget) | github.com/cli/cli; MIT | `gh --version` 2.103.3; owner logged in (GlitchMyWay); repo `alias-software/AliasBusinessSuite` created, `main` pushed; git credential helper set in repo-local config only |
| `github` plugin (MCP) | — | — | Anthropic marketplace, GitHub-hosted MCP | **deferred**: requires a fine-grained PAT in `GITHUB_PERSONAL_ACCESS_TOKEN`; `gh` covers PRs/branch protection meanwhile. Install after the owner creates the token |

Not installed by design: `code-review`, `feature-dev`, `pr-review-toolkit` plugins (overlap with built-in `/code-review` and the project agents), `serena` (overlaps LSP), any database MCP, Chrome DevTools MCP (revisit for performance work).

