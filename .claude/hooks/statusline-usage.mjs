#!/usr/bin/env node
// Project status line wrapper (owner rule 2026-11-28: pause at 90% of the 5-hour session limit).
// 1. Records the plan usage Claude Code passes to the status line (rate_limits.*) in .claude/state/usage.json,
//    which the usage-guard hook reads (hooks do not receive usage data themselves).
// 2. Renders the owner's own status line (~/.claude/statusline.ps1) unchanged, or a short fallback.
import { mkdirSync, writeFileSync, renameSync, existsSync, lstatSync as fs_lstat } from "node:fs";
import { spawnSync } from "node:child_process";
import path from "node:path";
import os from "node:os";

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
try { input = JSON.parse(raw || "{}"); } catch { /* render fallback only */ }

const projectDir = input?.workspace?.project_dir || process.env.CLAUDE_PROJECT_DIR || input?.cwd || process.cwd();
const rl = input?.rate_limits;
if (rl && (rl.five_hour || rl.seven_day)) {
  try {
    const dir = path.join(projectDir, ".claude", "state");
    mkdirSync(dir, { recursive: true });
    const snapshot = {
      recordedAt: new Date().toISOString(),
      sessionId: input.session_id ?? null,
      five_hour: rl.five_hour ? { used_percentage: rl.five_hour.used_percentage, resets_at: rl.five_hour.resets_at } : null,
      seven_day: rl.seven_day ? { used_percentage: rl.seven_day.used_percentage, resets_at: rl.seven_day.resets_at } : null,
    };
    const tmp = path.join(dir, `usage.${process.pid}.tmp`);
    writeFileSync(tmp, JSON.stringify(snapshot));
    renameSync(tmp, path.join(dir, "usage.json")); // atomic replace
  } catch { /* never break the status line */ }
}

// Render the owner's own status line if present (same input), else a minimal one.
const own = path.join(os.homedir(), ".claude", "statusline.ps1");
const pwsh = resolveExe("pwsh");
if (existsSync(own) && pwsh) {
  const r = spawnSync(pwsh, ["-NoProfile", "-NonInteractive", "-File", own], { input: raw, encoding: "utf8", timeout: 5000 });
  if (r.status === 0 && r.stdout) { process.stdout.write(r.stdout); process.exit(0); }
}
const pct = rl?.five_hour?.used_percentage;
process.stdout.write(`ALIAS${typeof pct === "number" ? ` · session ${Math.round(pct)}%` : ""}`);
