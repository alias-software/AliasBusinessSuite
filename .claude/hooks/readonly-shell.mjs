#!/usr/bin/env node
// PreToolUse hook (Bash) attached to read-only agents (code-reviewer, security-reviewer, docs-writer, performance).
// Allow-list based: anything not recognised as read-only is DENIED. Fails closed on parse problems.
const raw = await new Promise((resolve) => {
  let d = "";
  process.stdin.on("data", (c) => (d += c));
  process.stdin.on("end", () => resolve(d));
});

function decide(decision, reason) {
  process.stdout.write(JSON.stringify({
    hookSpecificOutput: { hookEventName: "PreToolUse", permissionDecision: decision, permissionDecisionReason: `[alias readonly-shell] ${reason}` },
  }));
  process.exit(0);
}
const deny = (r) => decide("deny", `${r}. This agent is read-only: use Read/Grep/Glob, or read-only git/test/scan commands. Ask the lead to make changes.`);

// Mode "auto" (registered in .claude/settings.json as a backstop): enforce only for read-only agent types,
// identified by the `agent_type` field Claude Code passes to hooks for subagent tool calls.
const RO_AGENTS = new Set(["code-reviewer", "security-reviewer", "docs-writer", "performance"]);
const autoMode = process.argv[2] === "auto";
let input;
try { input = JSON.parse(raw || "{}"); } catch { if (autoMode) process.exit(0); deny("unreadable hook input"); }
if (autoMode && !RO_AGENTS.has(String(input?.agent_type ?? ""))) process.exit(0);
const cmd = String(input?.tool_input?.command ?? "").trim();
if (!cmd) process.exit(0);

// 1. Tokenise into segments on unquoted | || && ; & and newlines; detect unquoted redirections and substitutions.
const segments = [];
let cur = [], word = "", q = null, i = 0, hadWord = false;
const pushWord = () => { if (hadWord) { cur.push(word); } word = ""; hadWord = false; };
const pushSeg = () => { pushWord(); if (cur.length) segments.push(cur); cur = []; };
while (i < cmd.length) {
  const c = cmd[i];
  if (q) {
    if (c === q) { q = null; i++; continue; }
    if (q === '"' && (c === "`" || (c === "$" && cmd[i + 1] === "("))) deny("command substitution is not allowed");
    if (q === '"' && c === "\\" && i + 1 < cmd.length) { word += cmd[i + 1]; i += 2; continue; }
    word += c; i++; continue;
  }
  if (c === "'" || c === '"') { q = c; hadWord = true; i++; continue; }
  if (c === "`" || (c === "$" && cmd[i + 1] === "(")) deny("command substitution is not allowed");
  if ((c === "<" || c === ">") && cmd[i + 1] === "(") deny("process substitution is not allowed");
  if (c === "\\" && i + 1 < cmd.length) { word += cmd[i + 1]; hadWord = true; i += 2; continue; }
  if (c === "\n" || c === ";") { pushSeg(); i++; continue; }
  if (c === "|" || c === "&") {
    // allow the fd-duplication forms 2>&1 / >&2 handled below; here & or | separates commands
    pushSeg(); i += cmd[i + 1] === c ? 2 : 1; continue;
  }
  if (c === ">" || c === "<") {
    // Only harmless redirections: 2>&1, >&2, >/dev/null, 2>/dev/null, <file (input)
    const rest = cmd.slice(i);
    const prev = word; // e.g. "2"
    let m;
    if (c === "<") { pushWord(); i++; continue; }
    if ((m = rest.match(/^>&[12]/))) { word = prev.replace(/[12]$/, ""); hadWord = word.length > 0; i += m[0].length; continue; }
    if ((m = rest.match(/^>>?\s*\/dev\/null\b/))) { word = prev.replace(/[12]$/, ""); hadWord = word.length > 0; i += m[0].length; continue; }
    deny("output redirection to a file is not allowed");
  }
  if (c === " " || c === "\t") { pushWord(); i++; continue; }
  word += c; hadWord = true; i++;
}
if (q) deny("unbalanced quotes");
pushSeg();
if (!segments.length) process.exit(0);

// 2. Per-command rules
const base = (w) => w.replace(/\\/g, "/").split("/").pop().toLowerCase().replace(/\.exe$/, "");
const SIMPLE = new Set(["cd", "ls", "cat", "head", "tail", "wc", "grep", "egrep", "fgrep", "cut", "tr", "diff", "cmp", "file", "stat", "pwd", "echo", "printf", "which", "du", "df", "basename", "dirname", "realpath", "jq", "true", "false", "test", "whoami", "sha256sum", "md5sum", "nl", "column", "comm"]);
// Deliberately absent (can run programs or write files): env, sed, awk, rg (--pre), tree (-o), uniq (OUT), sort (-o, --compress-program), less/more (!cmd), date (-s), xargs, interpreters and shells.
const GIT_READ = new Set(["status", "diff", "log", "show", "blame", "ls-files", "ls-tree", "rev-parse", "grep", "describe", "shortlog", "cat-file", "merge-base", "rev-list", "name-rev", "for-each-ref", "check-ignore", "reflog"]);

function checkSegment(words) {
  let w = words.slice();
  // VAR=x prefixes: only harmless variables. PAGER/EDITOR/BROWSER/GIT_*/GH_*/NODE_OPTIONS/LD_* etc. can make an
  // allowed command execute an arbitrary program.
  const SAFE_ENV = /^(CI|NO_COLOR|FORCE_COLOR|TERM|LANG|LC_ALL|TZ)=/;
  while (w.length && /^[A-Za-z_][A-Za-z0-9_]*=/.test(w[0])) {
    if (!SAFE_ENV.test(w[0])) deny(`environment prefix '${w[0].split("=")[0]}' is not allowed`);
    w.shift();
  }
  if (!w.length) return;
  const name = base(w[0]);
  const args = w.slice(1);
  const has = (re) => args.some((a) => re.test(a));

  if (SIMPLE.has(name)) {
    return;
  }
  if (name === "find") { if (has(/^-(delete|exec|execdir|ok|okdir|fprint|fprint0|fprintf|fls)$/)) deny("find with -delete/-exec/-fprint is not allowed"); return; }

  if (name === "git") {
    let k = 0;
    while (k < args.length && args[k].startsWith("-")) {
      if (args[k] === "-C") { k += 2; continue; }
      if (args[k] === "--no-pager" || args[k] === "--no-optional-locks") { k++; continue; }
      deny(`git global option '${args[k]}' is not allowed`);
    }
    const sub = args[k];
    const rest = args.slice(k + 1);
    // git accepts any unambiguous prefix of a long option (e.g. --op) and clustered short flags, so deny every
    // prefix of a dangerous long option, whatever its length, and any short cluster containing O (pager/orderfile).
    const DANGEROUS_LONG = ["output", "output-directory", "ext-diff", "textconv", "open-files-in-pager", "exec", "upload-pack", "receive-pack", "paginate"];
    for (const a of rest) {
      const m = a.match(/^--([^=]+)/);
      if (m && DANGEROUS_LONG.some((d) => d.startsWith(m[1]))) deny(`git option '--${m[1]}' is not allowed (output-to-file, external program or pager)`);
      if (/^-[^-]*O/.test(a)) deny("git short option -O (pager/orderfile) is not allowed");
    }
    if (GIT_READ.has(sub)) {
      if (sub === "reflog" && rest[0] && !["show", "list"].includes(rest[0]) && !rest[0].startsWith("-")) deny("only 'git reflog show' is allowed");
      return;
    }
    if (sub === "branch" && rest.every((a) => /^(--show-current|--list|-a|-r|-v|-vv|--all|--remotes|--contains|--merged|--no-merged)$/.test(a) || !a.startsWith("-") && rest.includes("--list"))) return;
    if (sub === "worktree" && rest[0] === "list") return;
    // ls-remote only with safe flags and https remotes: --upload-pack / -u and ext::, file:, ssh or local-path
    // remotes can execute commands or read outside the repo.
    if (sub === "ls-remote") {
      const ok = rest.length > 0 && rest.some((a) => /^https:\/\/[^\s]+$/.test(a)) &&
        rest.every((a) => /^(--tags|--heads|--refs|-t|-h|-q|--quiet|--exit-code)$/.test(a) || /^https:\/\/[^\s]+$/.test(a) || /^refs\/[\w./-]+(\^\{\})?$/.test(a));
      if (ok) return;
      deny("git ls-remote is limited to https remotes and safe flags");
    }
    if (sub === "stash" && rest[0] === "list") return;
    if (sub === "remote" && (rest.length === 0 || rest.every((a) => a === "-v"))) return;
    if (sub === "tag" && (rest.length === 0 || rest.every((a) => /^(-l|--list)$/.test(a) || !a.startsWith("-") && rest.includes("-l")))) return;
    if (sub === "config" && rest.length && rest.every((a) => /^(--get|--get-all|--list|-l|--show-origin|--local|--global)$/.test(a) || !a.startsWith("-")) && rest.some((a) => /^(--get|--get-all|--list|-l)$/.test(a))) return;
    deny(`'git ${sub ?? ""}' is not a read-only git command`);
  }

  if (name === "dotnet") {
    const s = args[0];
    if (["build", "test", "restore", "--info", "--version", "--list-sdks", "--list-runtimes"].includes(s)) return;
    if (s === "list" && args.includes("package")) return;
    if (s === "format" && args.includes("--verify-no-changes")) return;
    deny(`'dotnet ${s ?? ""}' is not allowed for read-only agents`);
  }
  if (name === "pnpm" || name === "npm") {
    const s = args[0];
    if (["lint", "typecheck", "test", "build", "audit", "ls", "list", "why", "outdated", "licenses", "view", "--version"].includes(s)) return;
    if (s === "run" && ["lint", "typecheck", "test", "build"].includes(args[1])) return;
    if (s === "exec" && args[1] === "playwright" && args[2] === "test") return;
    deny(`'${name} ${s ?? ""}' is not allowed for read-only agents`);
  }
  if (name === "npx" && args[0] === "playwright" && args[1] === "test") return;
  if (name === "gh") {
    const [s1, s2] = args;
    // Read-only GitHub queries only: `gh api` as GET (no method override, no fields, no input), and view/list/diff/checks.
    if (s1 === "api") {
      // Strict allow-list: one REST endpoint (not graphql) plus output-shaping flags only. Any other flag —
      // including short-flag clusters such as -iX — is denied, so no method override, fields or input can slip in.
      const rest = args.slice(1);
      const positional = [];
      for (let k = 0; k < rest.length; k++) {
        const a = rest[k];
        if (/^(--jq|-q|--template|-t|--cache)$/.test(a)) { k++; continue; }           // flag + value
        if (/^(--jq|--template|--cache)=/.test(a)) continue;
        if (/^(--paginate|--slurp|--include|-i|--silent|--verbose)$/.test(a)) continue;
        if (a === "-H" || a === "--header") { const v = rest[k + 1] ?? ""; if (!/^Accept:/i.test(v)) deny("gh api headers are limited to Accept"); k++; continue; }
        if (a.startsWith("-")) deny(`gh api option '${a}' is not allowed (GET-only allow-list)`);
        positional.push(a);
      }
      if (positional.length !== 1) deny("gh api needs exactly one endpoint");
      const ep = positional[0];
      if (/^\/?graphql\b/i.test(ep)) deny("gh api graphql is not allowed");
      if (/(^|\/)\.\.?(\/|$|\?)/.test(ep) || /%2e|%2f|%5c|\\/i.test(ep)) deny("gh api endpoint must not contain dot segments or encoded separators");
      if (ep.includes("://") || ep.startsWith("//") || !/^\/?(repos|orgs|users|search|rate_limit|meta)(\/[\w.\-\/{}?=&%:@+]*)?$/.test(ep)) deny("gh api is limited to relative GitHub REST paths (repos/, orgs/, users/, search/, rate_limit, meta)");
      return;
    }
    if (["pr", "run", "release", "repo", "issue", "workflow"].includes(s1) && ["view", "list", "diff", "checks", "status"].includes(s2)) {
      if (args.some((a) => /^--web(=|$)/.test(a) || /^-[A-Za-z]*w[A-Za-z]*(=.*)?$/.test(a))) deny("opening a browser is not allowed");
      if (args.some((a) => /^--hostname(=|$)/.test(a))) deny("gh --hostname is not allowed");
      return;
    }
    if (s1 === "auth" && s2 === "status" && args.length === 2) return; // bare form only: never --show-token / -t
    if (s1 === "--version" || s1 === "version") return;
    deny(`'gh ${s1 ?? ""} ${s2 ?? ""}' is not a read-only GitHub command`);
  }
  if (name === "node" && args.length === 1 && /(^|[\\/])\.claude[\\/]hooks[\\/]test-hooks\.mjs$/.test(args[0])) return;
  if (["gitleaks", "semgrep", "trivy"].includes(name)) {
    if (has(/^(-o|--output|--report-path|-r|--sarif-output|--json-output)/)) deny("scanner output-to-file options are not allowed; print to stdout");
    return;
  }
  if (name === "docker") {
    const s = args[0];
    if (["info", "ps", "images", "version"].includes(s)) return;
    if (s === "run") {
      // Strict option-by-option parse; the first positional is the image and must be a pinned scanner image.
      const IMAGE = /^(zricethezav\/gitleaks|ghcr\.io\/gitleaks\/gitleaks|semgrep\/semgrep|returntocorp\/semgrep|aquasec\/trivy)(:[\w.-]+)?(@sha256:[0-9a-f]{64})?$/;
      const ro = (m) => /:ro$/.test(m);
      let rm = false, image = null;
      for (let k = 1; k < args.length && image === null; k++) {
        const a = args[k];
        if (a === "--rm") { rm = true; continue; }
        if (a === "--network" || a === "--net") { if (args[k + 1] !== "none") deny("docker --network must be none"); k++; continue; }
        if (/^--net(work)?=/.test(a)) { if (!/=none$/.test(a)) deny("docker --network must be none"); continue; }
        if (a === "-v" || a === "--volume") { if (!ro(args[k + 1] ?? "")) deny("docker volume mounts must be read-only (:ro)"); k++; continue; }
        if (/^(-v=?|--volume=)/.test(a)) { if (!ro(a.replace(/^(-v=?|--volume=)/, ""))) deny("docker volume mounts must be read-only (:ro)"); continue; }
        if (a === "-w" || a === "--workdir" || a === "-e" || a === "--env" || a === "-u" || a === "--user") { k++; continue; }
        if (/^(--workdir|--env|--user)=/.test(a)) continue;
        if (a.startsWith("-")) deny(`docker run option '${a}' is not allowed (read-only agents)`);
        image = a;
      }
      if (!rm) deny("docker run must use --rm");
      if (!image || !IMAGE.test(image)) deny("docker run is limited to the pinned gitleaks/semgrep/trivy scanner images");
      return;
    }
    deny(`'docker ${s ?? ""}' is not allowed for read-only agents`);
  }
  deny(`'${name}' is not on the read-only allow-list`);
}

for (const seg of segments) checkSegment(seg);
process.exit(0);
