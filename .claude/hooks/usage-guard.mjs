#!/usr/bin/env node
// PreToolUse hook (all tools) — owner rule 2026-11-28:
//   >= 80% of the 5-hour session limit: warn (finish the step, commit, write the handover).
//   >= 90%: PAUSE — deny every tool except the handover (STATUS.md edits, git status/add/commit/log,
//           Control Room data writes, stopping background tasks) until the window resets.
// Reads .claude/state/usage.json written by statusline-usage.mjs. If no fresh snapshot exists the
// guard cannot know the usage and lets the call through (fail-open, documented limitation).
import { readFileSync } from "node:fs";
import path from "node:path";

// Exact status-line data: warn 80 / pause 90. Estimated data (usage-estimator.mjs, VS Code panel): warn 60 /
// pause 70 until the estimate is proven (28 Nov: usage outside Claude Code shares the quota and is invisible
// to the estimator, which then underestimates).
const EXACT = { WARN: 80, STOP: 90 };
const ESTIMATED = { WARN: 60, STOP: 70 };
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
    ((tool === "Bash" || tool === "PowerShell") && /^git\s+(status|add|commit|log|diff\s+--stat)\b/.test(cmd) && !/[;&|`$><]/.test(cmd.replace(/2>&1/g, ""))) ||
    /^(ArtifactData|TaskStop)$/.test(tool) || tool === "ToolSearch";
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
