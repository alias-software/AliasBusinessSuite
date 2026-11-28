#!/usr/bin/env node
// StopFailure hook (matcher: rate_limit). Runs WITHOUT the model when a turn ends because a usage limit was hit.
// Records what was in flight so the next session can resume safely (session-context.mjs reports it).
import { execFileSync } from "node:child_process";
import { mkdirSync, writeFileSync } from "node:fs";
import path from "node:path";

const raw = await new Promise((resolve) => {
  let d = "";
  process.stdin.on("data", (c) => (d += c));
  process.stdin.on("end", () => resolve(d));
});
let input = {};
try { input = JSON.parse(raw || "{}"); } catch { /* still record */ }

const root = process.env.CLAUDE_PROJECT_DIR || input.cwd || process.cwd();
const git = (args) => { try { return execFileSync("git", args, { cwd: root, encoding: "utf8", timeout: 10000 }).trim(); } catch { return "(unavailable)"; } };
const record = {
  interruptedAt: new Date().toISOString(),
  reason: input.error_type || input.reason || "rate_limit",
  sessionId: input.session_id ?? null,
  branch: git(["branch", "--show-current"]),
  lastCommits: git(["log", "--oneline", "-5"]).split("\n"),
  uncommitted: git(["status", "--short"]).split("\n").filter(Boolean),
};
try {
  const dir = path.join(root, ".claude", "state");
  mkdirSync(dir, { recursive: true });
  writeFileSync(path.join(dir, "interrupted.json"), JSON.stringify(record, null, 2));
} catch { /* never fail */ }
process.exit(0);
