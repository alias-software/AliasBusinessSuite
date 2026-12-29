#!/usr/bin/env node
// PreToolUse hook for Edit|Write|MultiEdit|NotebookEdit.
// Blocks: (1) writes to secret/key files, (2) content that looks like a real secret,
// (3) edits to migrations that are already committed to Git (add a new migration instead).
// Exit code 2 = block; stderr is shown to Claude.
import { execFileSync } from "node:child_process";
import path from "node:path";

const raw = await new Promise((resolve) => {
  let d = "";
  process.stdin.on("data", (c) => (d += c));
  process.stdin.on("end", () => resolve(d));
});

let input;
try {
  input = JSON.parse(raw || "{}");
} catch {
  process.exit(0); // never break the session on malformed input
}

const ti = input.tool_input ?? {};
const filePath = String(ti.file_path ?? ti.notebook_path ?? "");
const norm = filePath.replace(/\\/g, "/");
const base = path.posix.basename(norm).toLowerCase();

function block(msg) {
  process.stderr.write(`[alias guard-files] BLOCKED: ${msg}\n`);
  process.exit(2);
}

// 1. Protected file names/paths
const protectedPatterns = [
  /^\.env$/, /^\.env\.(?!example$)[^/]+$/, // .env, .env.local ... (example.env / .env.example allowed)
  /\.(pem|pfx|p12|key|jks|keystore)$/,
  /^id_(rsa|ed25519|ecdsa)$/,
  /^appsettings\.production\.json$/,
  /^secrets?\.json$/,
];
if (protectedPatterns.some((re) => re.test(base)) || /\/(secrets|private-keys|signing-keys)\//i.test(norm)) {
  block(`'${filePath}' is a protected secret/key path. Secrets live outside Git (user-secrets, env vars, secret store). Ask the human if this is really needed.`);
}

// Git's own settings and hooks decide where a push goes and what runs with it
// (Windows ignores letter case, trailing dots and spaces; ":" and "~1" are other names for the same file.)
const parts = norm.toLowerCase().split("/").map((s) => s.replace(/:.*$/, "").replace(/[. ]+$/, ""));
if (parts.some((s) => s === ".git" || /^git~\d/.test(s)) || parts.at(-1) === ".gitconfig" || parts.slice(-2).join("/") === "git/config") {
  block(`'${filePath}' is Git configuration. Use git commands, or ask the human.`);
}

// 2. Secret-looking content
const contents = [];
if (typeof ti.content === "string") contents.push(ti.content);
if (typeof ti.new_string === "string") contents.push(ti.new_string);
if (typeof ti.new_source === "string") contents.push(ti.new_source);
if (Array.isArray(ti.edits)) for (const e of ti.edits) if (typeof e?.new_string === "string") contents.push(e.new_string);
const text = contents.join("\n");

const secretPatterns = [
  [/-----BEGIN (RSA |EC |OPENSSH |DSA |ENCRYPTED )?PRIVATE KEY-----/, "private key block"],
  [/\bAKIA[0-9A-Z]{16}\b/, "AWS access key id"],
  [/\bgh[pousr]_[A-Za-z0-9]{36,}\b/, "GitHub token"],
  [/\bsk-ant-[A-Za-z0-9_-]{20,}/, "Anthropic API key"],
  [/\bsk-[A-Za-z0-9]{32,}\b/, "API secret key"],
  [/\bxox[baprs]-[A-Za-z0-9-]{10,}/, "Slack token"],
  [/AccountKey=[A-Za-z0-9+/=]{40,}/, "Azure storage key"],
];
for (const [re, label] of secretPatterns) {
  if (re.test(text)) block(`content contains what looks like a ${label}. Use a placeholder and load the real value from a secret store.`);
}
// Connection strings with a literal password that is not an obvious placeholder/dev value
// Only inside connection-string-like text (a Host/Server key followed by a password key),
// so ordinary C# property assignments are not flagged.
const pwRe = /(Host|Server|Data Source|Address)\s*=[^"'\n]*?;\s*(?:[A-Za-z ]+=[^;"'\n]*;\s*)*?(Password|Pwd)\s*=\s*([^;"'\s]+)/gi;
for (const m of text.matchAll(pwRe)) {
  const v = m[3];
  const allowed = /^(\$\{|\{|<|%|\$|changeme$|postgres$|alias_dev|dev_only|test$|testpassword$|example)/i;
  if (!allowed.test(v)) block(`content contains a literal connection-string password (key '${m[2]}'). Use user-secrets/env vars; only obvious local dev placeholders are allowed.`);
}

// 3. Committed migrations are immutable (EF model snapshot is regenerated, so it is allowed)
if (/\/migrations\//i.test(norm) && !/modelsnapshot\.cs$/i.test(base)) {
  try {
    const cwd = input.cwd || process.cwd();
    execFileSync("git", ["ls-files", "--error-unmatch", filePath], { cwd, stdio: "ignore" });
    block(`'${filePath}' is a committed migration. Never edit applied migrations; create a new migration (database agent owns migrations).`);
  } catch (e) {
    if (e?.code === "ENOENT") process.exit(0); // git not available: do not block
    // not tracked -> new migration, allowed
  }
}

process.exit(0);
