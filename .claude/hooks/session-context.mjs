#!/usr/bin/env node
// SessionStart hook: inject the current handover so every new session continues from STATUS.md,
// and report a previous session that was cut off by a usage limit (written by limit-interrupt.mjs).
import { readFileSync, existsSync } from "node:fs";
import path from "node:path";

const root = process.env.CLAUDE_PROJECT_DIR || process.cwd();
const MAX_CHARS = 6000; // keep well below the size at which Claude Code truncates hook output

let status = "";
try { status = readFileSync(path.join(root, "STATUS.md"), "utf8"); } catch { status = "(STATUS.md not found)"; }
// Only the "Current state" section: the handover history is read on demand.
const cut = status.indexOf("\n## Where things are");
let excerpt = cut > 0 ? status.slice(0, cut) : status;
if (excerpt.length > MAX_CHARS) excerpt = excerpt.slice(0, MAX_CHARS) + "\n…(truncated)";

const parts = [];
const interruptedFile = path.join(root, ".claude", "state", "interrupted.json");
if (existsSync(interruptedFile)) {
  try {
    const r = JSON.parse(readFileSync(interruptedFile, "utf8"));
    parts.push(
      `!! PREVIOUS SESSION WAS CUT OFF BY A USAGE LIMIT at ${r.interruptedAt} (branch ${r.branch}).`,
      `   Uncommitted files at that moment: ${r.uncommitted?.length ? r.uncommitted.join(" | ") : "none"}.`,
      `   Last commits: ${(r.lastCommits || []).slice(0, 3).join(" | ")}.`,
      "   Before new work: check git status, finish or commit the interrupted step, resume background agents with SendMessage, update STATUS.md, then delete .claude/state/interrupted.json.",
      "----",
    );
  } catch { /* ignore */ }
}
parts.push(
  "ALIAS session handover — 'Current state' of STATUS.md below. Read the rest of STATUS.md and the files it points to before acting.",
  "Rules: approved milestone only; review agents (code-reviewer, security-reviewer, qa) run in separate contexts; record ACTUAL command results in STATUS.md (`handover` skill).",
  "Usage rule (owner, 2026-11-28): at 80% of the 5-hour limit finish the current step and hand over; at 90% pause (usage-guard hook) until the reset. Work in small commits.",
  "----",
  excerpt,
);
process.stdout.write(parts.join("\n"));
