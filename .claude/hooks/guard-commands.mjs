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
  [g(String.raw`push\b[^\n]*(?:\s--force\b|\s-f\b|\s--force-with-lease\b|\s\+\S)`), "force push"],
  [g(String.raw`reset\s+--hard\b`), "git reset --hard discards work"],
  [g(String.raw`clean\s+-[a-z]*f`), "git clean deletes untracked files"],
  [g(String.raw`(?:branch\s+-D|checkout\s+--\s|restore\s+--source|stash\s+(?:drop|clear)|filter-branch|filter-repo)`), "discards branch, stash or file changes / rewrites history"],
  [g(String.raw`(?:remote\s+(?:add|set-url|rename)\b|config\b[^\n]*\b(?:remote\.[\w.-]+\.(?:url|pushurl)|url\.[^\s]+\.(?:insteadOf|pushInsteadOf))\b)`), "changes git remotes"],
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

// Push allow-list. Only `git [-C <dir>] push [-q|--quiet|-u|--set-upstream|-v] origin <branch>` passes silently,
// where <branch> is a plain name other than main/master/HEAD. Everything else asks: bare push (target depends on
// local state), raw URL / scp-style / path destinations, refspecs with ':' or '+', --mirror/--all/--delete/--prune,
// clustered short flags, quoting, and `-c`/`--config-env` before push (remote.*.url, url.*.insteadOf, core.sshCommand).
const PUSH = new RegExp(String.raw`\bgit((?:\s+(?:-[Cc]\s+\S+|--[\w-]+(?:=\S+)?))*)\s+push\b([^\n;&|]*)`, "gi");
const PUSH_OPTS = new Set(["-q", "--quiet", "-u", "--set-upstream", "-v", "--verbose"]);
const PROTECTED_BRANCH = /^(?:main|master|HEAD)$/i;
for (const m of cmd.matchAll(PUSH)) {
  const globals = m[1] ?? "";
  const tokens = (m[2] ?? "").trim().split(/\s+/).filter((t) => t && !/^\d*>/.test(t));
  const why = (r) => out("ask", `push outside the allow-list (${r}); only \`git push [-q|-u] origin <branch>\` for a non-main branch is silent — human confirmation required`);
  if (/(?:^|\s)(?:-c|--config-env)\b/.test(globals)) why("git -c / --config-env before push");
  if (/["'`\\$]/.test(m[2] ?? "")) why("quoted or expanded arguments");
  const positional = [];
  for (const t of tokens) {
    if (t.startsWith("-")) { if (!PUSH_OPTS.has(t)) why(`option ${t}`); continue; }
    positional.push(t);
  }
  if (positional.length !== 2) why(positional.length === 0 ? "no explicit remote and branch" : "unexpected arguments");
  if (positional[0] !== "origin") why("remote other than origin");
  if (!/^[A-Za-z0-9][\w.\/-]*$/.test(positional[1]) || PROTECTED_BRANCH.test(positional[1])) why("refspec is not a plain non-main branch name");
}

if (UPLOAD_TOOL.test(cmd)) out("ask", "file transfer tool (outward-facing) — human confirmation required");
if (UPLOAD_FLAGS.test(cmd) && NON_LOCAL_URL.test(cmd)) out("ask", "sends data to a non-local URL — human confirmation required");

process.exit(0);
