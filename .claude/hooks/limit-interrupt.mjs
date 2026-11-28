#!/usr/bin/env node
// StopFailure hook (matcher: rate_limit). Runs WITHOUT the model when a turn ends because a usage limit was hit.
// Records what was in flight so the next session can resume safely (session-context.mjs reports it).
import { execFileSync } from "node:child_process";
import { mkdirSync, writeFileSync, existsSync, lstatSync as fs_lstat } from "node:fs";
import path from "node:path";

// Resolve an executable from absolute PATH entries only, never the current directory (on Windows the
// process loader searches the cwd before PATH, so a planted pwsh.exe/git.exe in the repo would run).
function resolveExe(name) {
  const exts = process.platform === "win32" ? [".exe"] : [""];
  const cwd = path.resolve(process.cwd()).toLowerCase();
  for (const dir of (process.env.PATH || "").split(path.delimiter)) {
    if (!dir || !path.isAbsolute(dir) || path.resolve(dir).toLowerCase() === cwd) continue;
    for (const e of exts) {
      const p = path.join(dir, name + e);
      // lstat, not exists: Microsoft Store app aliases (e.g. pwsh.exe in WindowsApps) are reparse points that existsSync reports as missing.
      try { fs_lstat(p); return p; } catch { /* not here */ }
    }
  }
  return null;
}

const raw = await new Promise((resolve) => {
  let d = "";
  process.stdin.on("data", (c) => (d += c));
  process.stdin.on("end", () => resolve(d));
});
let input = {};
try { input = JSON.parse(raw || "{}"); } catch { /* still record */ }

const root = process.env.CLAUDE_PROJECT_DIR || input.cwd || process.cwd();
const gitExe = resolveExe("git");
const git = (args) => { if (!gitExe) return "(unavailable)"; try { return execFileSync(gitExe, args, { cwd: root, encoding: "utf8", timeout: 10000 }).trim(); } catch { return "(unavailable)"; } };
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
