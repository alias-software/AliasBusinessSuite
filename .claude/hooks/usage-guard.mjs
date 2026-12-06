#!/usr/bin/env node
// PreToolUse hook (all tools) — owner rule 2026-11-28:
//   >= 80% of the 5-hour session limit: warn (finish the step, commit, write the handover).
//   >= 90% (estimate: 85%): PAUSE — deny every tool except the handover (STATUS.md edits, git status/add/commit/log/push,
//           Control Room data writes, stopping background tasks) until the window resets.
// Reads .claude/state/usage.json written by statusline-usage.mjs. If no fresh snapshot exists the
// guard cannot know the usage and lets the call through (fail-open, documented limitation).
import { readFileSync } from "node:fs";
import path from "node:path";

// Exact status-line data: warn 80 / pause 90. Estimated data (usage-estimator.mjs, VS Code panel): warn 75 /
// pause 85 — owner decision 2026-12-05 (was 60/70). Caveat: usage outside Claude Code shares the quota and is
// invisible to the estimator, which can then underestimate.
const EXACT = { WARN: 80, STOP: 90 };
const ESTIMATED = { WARN: 75, STOP: 85 };

// Handover shell commands allowed while paused: an optional leading `cd <dir> &&`, then one or more git
// status/add/commit/log/diff --stat/push commands joined by `&&`. Quoted text (commit messages, which contain
// `<noreply@…>`) is ignored for the metacharacter check, except `$` and backticks inside double quotes.
function isHandoverShell(cmd) {
  const doubleQuoted = [...cmd.matchAll(/"((?:[^"\\]|\\.)*)"/g)].map((m) => m[1]);
  if (doubleQuoted.some((s) => /[$`]/.test(s))) return false;
  const bare = cmd.replace(/"(?:[^"\\]|\\.)*"|'[^']*'/g, "Q").replace(/2>&1/g, "");
  const parts = bare.split("&&").map((s) => s.trim());
  if (parts.some((p) => p === "" || /[;|`$><&\n]/.test(p))) return false;
  if (/^cd\s+\S+$/.test(parts[0]) && parts.length > 1) parts.shift();
  return parts.every((p) => /^git(\s+-C\s+\S+)?\s+(status|add|commit|log|diff\s+--stat|push)\b/.test(p));
}
const MAX_AGE_MS = 20 * 60 * 1000; // ignore snapshots older than 20 minutes

const raw = await new Promise((resolve) => {
  let d = "";
  process.stdin.on("data", (c) => (d += c));
  process.stdin.on("end", () => resolve(d));
});
let input = {};
try { input = JSON.parse(raw || "{}"); } catch { process.exit(0); }

const projectDir = process.env.CLAUDE_PROJECT_DIR || input.cwd || process.cwd();
const file = process.env.ALIAS_USAGE_FILE || path.join(projectDir, ".claude", "state", "usage.json");
const now = Number(process.env.ALIAS_NOW_MS || Date.now()); // ALIAS_NOW_MS: test override only

let snap;
try { snap = JSON.parse(readFileSync(file, "utf8")); } catch { process.exit(0); }
const { WARN, STOP } = snap?.source === "estimate" ? ESTIMATED : EXACT;
const kind = snap?.source === "estimate" ? "estimated " : "";
const fh = snap?.five_hour;
const pct = Number(fh?.used_percentage);
const resetsAt = Number(fh?.resets_at) * 1000;
const age = now - Date.parse(snap?.recordedAt ?? "");
if (!Number.isFinite(pct) || !(age >= 0 && age <= MAX_AGE_MS)) process.exit(0);
if (Number.isFinite(resetsAt) && now >= resetsAt) process.exit(0); // window has reset

const resetText = Number.isFinite(resetsAt)
  ? new Date(resetsAt).toLocaleTimeString("en-GB", { hour: "2-digit", minute: "2-digit", timeZone: "Africa/Casablanca" }) + " (Casablanca)"
  : "the next reset";

function out(obj) { process.stdout.write(JSON.stringify(obj)); process.exit(0); }

if (pct >= STOP) {
  const tool = String(input.tool_name ?? "");
  const ti = input.tool_input ?? {};
  const target = String(ti.file_path ?? "").replace(/\\/g, "/");
  const cmd = String(ti.command ?? "").trim();
  const handoverAllowed =
    ((tool === "Edit" || tool === "Write" || tool === "MultiEdit") && /(^|\/)(STATUS\.md|docs\/status\/HISTORY\.md)$/.test(target)) ||
    ((tool === "Bash" || tool === "PowerShell") && isHandoverShell(cmd)) ||
    /^(ArtifactData|TaskStop)$/.test(tool) || /^mcp__claude-artifacts__db_(write|get)$/.test(tool) || tool === "ToolSearch";
  if (handoverAllowed) process.exit(0);
  out({
    hookSpecificOutput: {
      hookEventName: "PreToolUse",
      permissionDecision: "deny",
      permissionDecisionReason:
        `[alias usage-guard] PAUSED: ${kind}${Math.round(pct)}% of the 5-hour session limit is used (pause threshold ${STOP}%). ` +
        `Do not start or continue work. Only the handover is allowed: update STATUS.md (what is done, what is in progress, exact next step), ` +
        `git add/commit it, post a short Control Room message, stop background agents, then tell the owner work is paused until ${resetText}.`,
    },
  });
}
if (pct >= WARN) {
  // No permissionDecision here: returning "allow" would skip the normal permission prompts and "ask" rules.
  out({
    hookSpecificOutput: {
      hookEventName: "PreToolUse",
      additionalContext:
        `[alias usage-guard] WARNING: ${kind}${Math.round(pct)}% of the 5-hour session limit is used (pause at ${STOP}%, resets ${resetText}). ` +
        `Finish the current small step, commit, and keep STATUS.md current; do not start large new work or new subagents.`,
    },
  });
}
process.exit(0);
