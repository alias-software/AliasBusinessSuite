#!/usr/bin/env node
// PreToolUse hook for Bash|PowerShell.
// deny = never allowed for agents; ask = destructive, secret-touching or outward-facing: the human confirms each time.
// Plain (non-force) `git push` is not asked: the owner authorized pushes on 2026-12-06 / 2026-12-22, and `main` is
// protected server-side by the `protect-main` ruleset. See the push allow-list below: anything else still asks.
// Pattern-based defence in depth only — permissions, reviews and CI scanners remain the primary controls.
const raw = await new Promise((resolve) => {
  let d = "";
  process.stdin.on("data", (c) => (d += c));
  process.stdin.on("end", () => resolve(d));
});

let input;
try {
  input = JSON.parse(raw || "{}");
} catch {
  process.exit(0);
}
const cmd = String(input.tool_input?.command ?? "");

// `git` followed by optional global options (-C <dir>, -c k=v, --git-dir=..., --no-pager ...) then the subcommand
const GIT = String.raw`\bgit(?:\s+(?:-[Cc]\s+\S+|--[\w-]+(?:=\S+)?))*\s+`;
const g = (sub) => new RegExp(GIT + sub, "i");

// Recursive delete in bash, PowerShell or cmd
const RECURSIVE_DELETE =
  /\brm\s+(?:-\S+\s+)*-(?:[a-z]*r|-recursive)|\b(?:Remove-Item|ri|rm|del|erase)\b[^\n|;&]*\s-(?:Recurse|r)\b|\b(?:rd|rmdir)\b[^\n|;&]*\s\/s\b|\b(?:del|erase)\b[^\n|;&]*\s\/s\b/i;
// Root, home and system locations (Windows, Git Bash, Linux)
const DANGEROUS_TARGET =
  /(?:^|[\s"'=])(?:[A-Za-z]:[\\/]?(?:\*|Windows|Users|Program Files[^\\/"']*|ProgramData)?[\\/]?|\/(?:\*|[a-z]|etc|usr|bin|boot|var|home|opt|root|Users)?\/?|~[\\/]?\*?|\$HOME[\\/]?|\$env:(?:USERPROFILE|HOMEDRIVE|SystemRoot|ProgramFiles)[\\/]?|%USERPROFILE%[\\/]?)(?=$|[\s"';|&])/i;
const ABSOLUTE_PATH = /(?:^|[\s"'=])(?:[A-Za-z]:[\\/]|\/[a-z]\/|~[\\/]|\$HOME|\$env:)/i;

// Secret files must not be read or copied through the shell (the Read tool deny-list does not cover shell reads)
const SECRET_PATH =
  /(?:^|[\s"'\/\\=])(?:\.env(?!\.example\b)(?:\.[\w.-]+)?|[\w.-]+\.(?:pem|pfx|p12|key|jks|keystore|p8)|id_(?:rsa|ed25519|ecdsa)|\.credentials\.json|appsettings\.Production\.json)(?=$|[\s"';|&)])|(?:^|[\s"'\/\\])(?:secrets|signing-keys|\.ssh|\.aws|\.azure)[\\/]/i;

// Data leaving the machine
const UPLOAD_TOOL = /(?:^|[\s;|&(])(?:scp|sftp|rsync|ftp|nc|ncat|netcat|socat)\s/i;
const UPLOAD_FLAGS =
  /\b(?:curl|wget)\b[^\n|;&]*\s(?:-T|--upload-file|-d|--data(?:-\w+)?|-F|--form|--post-file|--post-data|-X\s*(?:POST|PUT|PATCH))\b|\b(?:Invoke-WebRequest|Invoke-RestMethod|iwr|irm)\b[^\n|;&]*\s-(?:InFile|Body|Method\s+(?:Post|Put|Patch))\b/i;
const NON_LOCAL_URL = /https?:\/\/(?!(?:localhost|127\.0\.0\.1|\[::1\])(?:[:/]|$))/i;

const deny = [
  [/--(?:allow-)?dangerously-skip-permissions\b|--permission-mode[=\s]+["']?bypassPermissions\b/i, "bypassing Claude Code permissions is not allowed in this project"],
  [g(String.raw`[^\n]*\s--no-verify\b`), "skipping git hooks (--no-verify) is not allowed"],
  [/\b(?:curl|wget)\b[^|\n]*\|\s*(?:sudo\s+)?(?:ba|z)?sh\b/i, "piping a downloaded script into a shell is not allowed"],
  [/\b(?:iwr|irm|Invoke-WebRequest|Invoke-RestMethod)\b[^|\n]*\|\s*(?:iex|Invoke-Expression)\b/i, "piping a downloaded script into Invoke-Expression is not allowed"],
  [/\b(?:Format-Volume|Clear-Disk|Initialize-Disk|diskpart)\b|\bformat\s+[A-Za-z]:/i, "disk formatting is not allowed"],
  // D-08: the product owner keeps final merge approval (GitHub Free cannot enforce branch protection on private repos)
  [/\bgh(?:\.exe)?["']?\s+pr\s+merge\b|\bgh(?:\.exe)?["']?\s+api\b[^\n]*\/(?:pulls\/\d+\/merge|merges)\b/i, "merging pull requests is reserved for the product owner"],
];

function out(decision, reason) {
  process.stdout.write(JSON.stringify({
    hookSpecificOutput: {
      hookEventName: "PreToolUse",
      permissionDecision: decision,
      permissionDecisionReason: `[alias guard-commands] ${reason}`,
    },
  }));
  process.exit(0);
}

for (const [re, reason] of deny) if (re.test(cmd)) out("deny", reason);

if (RECURSIVE_DELETE.test(cmd)) {
  if (DANGEROUS_TARGET.test(cmd)) out("deny", "recursive delete of a drive root, home or system directory");
  if (ABSOLUTE_PATH.test(cmd)) out("ask", "recursive delete with an absolute path — human confirmation required");
}

const ask = [
  [g(String.raw`push\b[^\n]*(?:\s--force(?![-\w])|\s-f\b|\s--force-with-lease=|\s\+\S)`), "force push"],
  [g(String.raw`reset\s+--hard\b`), "git reset --hard discards work"],
  [g(String.raw`clean\s+-[a-z]*f`), "git clean deletes untracked files"],
  [g(String.raw`(?:branch\s+-D|checkout\s+--\s|restore\s+--source|stash\s+(?:drop|clear)|filter-branch|filter-repo)`), "discards branch, stash or file changes / rewrites history"],
  // Broad detection (any git spelling or global options before the subcommand); false positives only prompt.
  [/git[\s\S]*\bremote\b[\s\S]*\b(?:add|set-url|rename|set-branches)\b/i, "changes git remotes"],
  [/git[\s\S]*\bconfig\b[\s\S]*\b(?:(?:remote|url|branch|push|include|includeIf|credential)\.\S|core\.(?:sshCommand|hooksPath|askPass|gitProxy)\b)/i, "git config write that can change push destination, credentials or hooks"],
  [/\bDROP\s+(?:DATABASE|SCHEMA|TABLE)\b|\bTRUNCATE\b/i, "destructive SQL"],
  [/\bdotnet\s+ef\s+database\s+drop\b/i, "drops a database"],
  [/\b(?:npm|pnpm|yarn)\s+(?:publish|login|adduser)\b|\bdotnet\s+nuget\s+push\b/i, "publishing a package (outward-facing)"],
  [/\b(?:npm|pnpm)\s+(?:i|install|add)\s+(?:-g|--global)\b|\bdotnet\s+tool\s+install\s+(?:-g|--global)\b|\b(?:winget|choco|scoop)\s+install\b|\bInstall-Module\b/i, "global tool install changes the machine environment"],
  [/\bdocker\s+(?:push|login|system\s+prune|volume\s+(?:rm|prune))\b/i, "outward-facing or destructive docker command"],
  [/\bgh(?:\.exe)?["']?\s+(?:repo\s+(?:delete|archive|rename|edit)|release\s+(?:create|delete)|secret\s+(?:set|delete)|auth\s+(?:logout|refresh|token))\b|\bgh(?:\.exe)?["']?\s+api\b[^\n]*(?:-X|--method)\s*(?:DELETE|PUT|PATCH|POST)\b/i, "GitHub repository/settings change, release or secret operation"],
  [/\b(?:prod|production)\b[^\n]*(?:Host=|Server=|postgres(?:ql)?:\/\/)|(?:Host=|Server=|postgres(?:ql)?:\/\/)[^\n]*\b(?:prod|production)\b/i, "command references a production-looking database"],
  [SECRET_PATH, "command touches a protected secret file or credential store"],
  [/\b(?:setx|\[Environment\]::SetEnvironmentVariable)\b|\bSet-ItemProperty\b[^\n]*HK(?:LM|CU):/i, "changes machine/user environment or registry"],
];
for (const [re, reason] of ask) if (re.test(cmd)) out("ask", `${reason} — human confirmation required`);

// Push allow-list: broad detection, narrow approval, fail closed. If the raw command names git (git, git.exe,
// quoted) and the word push or send-pack anywhere, it asks unless ALL of these hold:
//   - no quotes, backticks, backslashes, $ expansion, parentheses or newlines anywhere in the command
//     (no quote-aware parsing is attempted: any of these simply asks);
//   - no GIT_* environment assignment;
//   - after removing redirections (targets stop at shell metacharacters), every ;/&/|-separated segment that
//     contains push or send-pack is exactly: git [-C <plain-dir>] push [-q|--quiet|-u|--set-upstream|-v|--verbose]...
//     origin <branch>, with <branch> a plain name, not main/master/HEAD, not refs/... or heads/..., no "..".
//     A force push is silent only with BOTH --force-with-lease and --force-if-includes (a bare lease is no protection
//     after a fetch, which moves the remote-tracking ref it compares against; --force-if-includes also requires the
//     remote tip to be in the local branch's reflog) and only to an agent branch prefix (m1/, ci/, chore/, ...).
//     Owner 2026-12-22: rebasing working branches onto main needs it. --force, -f, --force-with-lease=<ref>,
//     +refspec, a lease alone and any force to main/master still ask.
// False positives (e.g. the word push in a commit message on the same command line) only produce a prompt.
const AGENT_BRANCH = /^(?:m\d+|ci|chore|fix|feat|docs|test)\/[A-Za-z0-9][\w.\/-]*$/;
const MENTIONS_PUSH = /git[\s\S]*\b(?:push|send-pack)\b/i;
if (MENTIONS_PUSH.test(cmd)) {
  const ASK_PUSH = "push outside the allow-list; only an unquoted `git [-C dir] push [-q|-u|-v] origin <branch>` for a non-main branch is silent — human confirmation required";
  if (/["'`\\$()\r\n]/.test(cmd)) out("ask", ASK_PUSH + " (quoting, expansion or line breaks present)");
  if (/\bGIT_[A-Z0-9_]+\s*=/i.test(cmd)) out("ask", "push with a GIT_* environment variable — human confirmation required");
  const T = String.raw`[^\s;&|<>()]+`;
  const stripped = cmd
    .replace(/\d*>&\d+/g, " ")
    .replace(new RegExp(String.raw`&>>?\s*` + T, "g"), " ")
    .replace(new RegExp(String.raw`\d*>>?\s*` + T, "g"), " ")
    .replace(new RegExp(String.raw`\d*<\s*` + T, "g"), " ");
  const SAFE_PUSH =
    /^\s*git(?:\s+-C\s+[A-Za-z0-9_.\/:-]+)?\s+push(?:\s+(?:-q|--quiet|-u|--set-upstream|-v|--verbose|--force-with-lease|--force-if-includes))*\s+origin\s+([A-Za-z0-9][\w.\/-]*)(?:\s+(?:-q|--quiet|-u|--set-upstream|-v|--verbose|--force-with-lease|--force-if-includes))*\s*$/;
  for (const seg of stripped.split(/[;&|]/)) {
    if (!/\b(?:push|send-pack)\b/i.test(seg)) continue;
    const m = SAFE_PUSH.exec(seg);
    const branch = m?.[1] ?? "";
    if (!m || /^(?:main|master|HEAD)$/i.test(branch) || /^(?:refs|heads)\//i.test(branch) || branch.includes(".."))
      out("ask", ASK_PUSH);
    const lease = /\s--force-with-lease\b/.test(seg), includes = /\s--force-if-includes\b/.test(seg);
    if (lease || includes) {
      if (!(lease && includes)) out("ask", "force push needs both --force-with-lease and --force-if-includes to be silent — human confirmation required");
      if (!AGENT_BRANCH.test(branch)) out("ask", "force push to a branch outside the agent prefixes (m1/, m2/, ci/, chore/, fix/, feat/, docs/, test/) — human confirmation required");
    }
  }
}

if (UPLOAD_TOOL.test(cmd)) out("ask", "file transfer tool (outward-facing) — human confirmation required");
if (UPLOAD_FLAGS.test(cmd) && NON_LOCAL_URL.test(cmd)) out("ask", "sends data to a non-local URL — human confirmation required");

process.exit(0);
