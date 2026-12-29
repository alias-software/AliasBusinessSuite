#!/usr/bin/env node
// PreToolUse hook (Edit|Write|MultiEdit|NotebookEdit) attached to agents whose write scope is limited.
// Usage: node path-scope.mjs <profile>   profiles: docs | architect | performance | qa
import { lstatSync, realpathSync } from "node:fs";
import path from "node:path";

// Usage: node path-scope.mjs <profile> | auto
// "auto" (registered in .claude/settings.json as a backstop) picks the profile from the `agent_type`
// field Claude Code passes for subagent tool calls; other callers are not restricted by this hook.
const AGENT_PROFILES = { "docs-writer": "docs", architect: "architect", performance: "performance", qa: "qa" };
let profile = process.argv[2] || "";
const raw = await new Promise((resolve) => {
  let d = "";
  process.stdin.on("data", (c) => (d += c));
  process.stdin.on("end", () => resolve(d));
});
if (profile === "auto") {
  let at = "";
  try { at = String(JSON.parse(raw || "{}").agent_type ?? ""); } catch { process.exit(0); }
  profile = AGENT_PROFILES[at];
  if (!profile) process.exit(0);
}
function deny(reason) {
  process.stdout.write(JSON.stringify({
    hookSpecificOutput: { hookEventName: "PreToolUse", permissionDecision: "deny", permissionDecisionReason: `[alias path-scope:${profile}] ${reason}` },
  }));
  process.exit(0);
}
let input;
try { input = JSON.parse(raw || "{}"); } catch { deny("unreadable hook input"); }
const ti = input?.tool_input ?? {};
const target = String(ti.file_path ?? ti.notebook_path ?? "");
if (!target) deny("no target path");

const root = path.resolve(process.env.CLAUDE_PROJECT_DIR || input.cwd || process.cwd());
const abs = path.resolve(input.cwd || root, target);
let rel = path.relative(root, abs).replace(/\\/g, "/");
if (rel.startsWith("..") || path.isAbsolute(rel)) deny(`'${target}' is outside the project`);
// Git worktrees for parallel tasks live in .claude/worktrees/<name>/ (CLAUDE.md): judge the path inside the
// worktree, so a scoped agent gets the same scope there as in the main checkout.
// Windows ignores letter case and trailing dots or spaces in names, so `.Claude` and `.claude.` are `.claude`:
// compare the normalised form. ":" (alternate data streams) and "~<digit>" (8.3 short names) are refused.
if (/:|~\d/.test(rel)) deny(`'${target}' uses a name form that cannot be checked`);
const norm = (p) => p.split("/").map((s) => s.replace(/[. ]+$/, "").toLowerCase()).join("/");
const wt = /^\.claude\/worktrees\/[^/]+\/(.+)$/.exec(norm(rel));
if (wt) rel = rel.split("/").slice(3).join("/");
if (/^\.claude(?:\/|$)/.test(norm(rel))) deny(`'${rel}' is Claude configuration`);
// A link inside the scope must not lead out of it: the real parent directory must be the one that was named.
{
  let dir = path.dirname(abs);
  // lstat, not exists: a link whose target is missing must be found too
  while (!lstatSync(dir, { throwIfNoEntry: false }) && path.dirname(dir) !== dir) dir = path.dirname(dir);
  let same = false;
  try {
    const real = path.relative(realpathSync.native(root), realpathSync.native(dir)).replace(/\\/g, "/");
    same = norm(real) === norm(path.relative(root, dir).replace(/\\/g, "/"));
  } catch { /* unreadable: denied below */ }
  try { if (lstatSync(abs, { throwIfNoEntry: false })?.isSymbolicLink()) same = false; } catch { same = false; }
  if (!same) deny(`'${target}' goes through a link`);
}

const RULES = {
  // Markdown documentation anywhere except Claude configuration
  docs: (p) => /\.md$/i.test(p) && !p.startsWith(".claude/"),
  // Architecture records and design packs only
  architect: (p) => /^docs\/.+\.md$/i.test(p),
  performance: (p) => /^(tests\/performance|docs\/performance)\//i.test(p),
  // Test code and QA notes only (never production source)
  qa: (p) => /^tests\//i.test(p) || /^web\/.*\/(e2e|tests?|__tests__)\//i.test(p) || /\.(test|spec)\.[cm]?[jt]sx?$/i.test(p) || /^docs\/qa\/.+\.md$/i.test(p),
};
const rule = RULES[profile];
if (!rule) deny(`unknown profile '${profile}'`);
if (!rule(rel)) deny(`'${rel}' is outside this agent's write scope`);
process.exit(0);
