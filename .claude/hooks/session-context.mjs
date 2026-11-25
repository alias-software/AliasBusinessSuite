#!/usr/bin/env node
// SessionStart hook: inject the current handover so every new session continues from STATUS.md.
import { readFileSync } from "node:fs";
import path from "node:path";

const root = process.env.CLAUDE_PROJECT_DIR || process.cwd();
let status = "";
try {
  status = readFileSync(path.join(root, "STATUS.md"), "utf8");
} catch {
  status = "(STATUS.md not found)";
}
const lines = status.split(/\r?\n/);
const excerpt = lines.slice(0, 60).join("\n");
process.stdout.write(
  [
    "ALIAS session handover (first 60 lines of STATUS.md). Read the full STATUS.md and the files it points to before acting.",
    "Rules: approved milestone only; review agents (code-reviewer, security-reviewer, qa) run in separate contexts; record ACTUAL command results in STATUS.md at handover (use the `handover` skill).",
    "----",
    excerpt,
    lines.length > 60 ? `... (${lines.length - 60} more lines in STATUS.md)` : "",
  ].join("\n"),
);
