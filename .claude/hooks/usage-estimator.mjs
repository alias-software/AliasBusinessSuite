#!/usr/bin/env node
// Usage ESTIMATOR for the 5-hour session limit (owner request 2026-11-28).
// The VS Code panel never runs the status line, so the exact percentage is not available to hooks.
// This script estimates it from Claude Code's own local session logs (~/.claude/projects/**/*.jsonl):
//   * every assistant reply records model + token usage; replies are de-duplicated by message id;
//   * tokens are weighted roughly by relative price (output > input > cache write > cache read; Opus > Sonnet > Haiku);
//   * 5-hour windows are rebuilt from the activity itself (a window starts at the first reply after the
//     previous window ended and lasts 5 hours), across ALL projects (the limit is account-wide);
//   * the weighted total is converted to a percentage with a calibration point taken from a moment the
//     owner read the real percentage (e.g. "93% at 2026-11-28T11:14:59Z").
// It reads only local log files: no credentials, no network. Output: .claude/state/usage.json
// (same shape as the status line snapshot, plus source:"estimate"), which usage-guard.mjs reads.
//
// Usage:
//   node usage-estimator.mjs --once                      compute and write the snapshot
//   node usage-estimator.mjs --daemon                    loop every 60 s (single instance via pid file)
//   node usage-estimator.mjs --calibrate 93 [--at ISO]   set the calibration (default --at = now)
//   node usage-estimator.mjs --report                    print windows and the current estimate
import { readFileSync, writeFileSync, renameSync, mkdirSync, readdirSync, statSync } from "node:fs";
import path from "node:path";
import os from "node:os";

const WINDOW_MS = 5 * 60 * 60 * 1000;
const SCAN_MS = 30 * 60 * 60 * 1000; // look back 30 h to rebuild window boundaries
const projectDir = process.env.CLAUDE_PROJECT_DIR || path.resolve(path.dirname(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, "$1")), "..", "..");
const stateDir = path.join(projectDir, ".claude", "state");
const snapFile = path.join(stateDir, "usage.json");
const calFile = path.join(stateDir, "usage-calibration.json");
const pidFile = path.join(stateDir, "usage-estimator.pid");
const logsRoot = process.env.ALIAS_CLAUDE_PROJECTS || path.join(os.homedir(), ".claude", "projects");

const MODEL_WEIGHT = (m = "") => (/haiku/i.test(m) ? 0.2 : /sonnet/i.test(m) ? 0.6 : 1); // relative to Opus
function weigh(u = {}, model) {
  const c = u.cache_creation || {};
  const write1h = Number(c.ephemeral_1h_input_tokens ?? 0);
  const write5m = Number(c.ephemeral_5m_input_tokens ?? (u.cache_creation_input_tokens ?? 0) - write1h);
  const units =
    Number(u.input_tokens ?? 0) * 1 +
    Number(u.output_tokens ?? 0) * 5 +
    Math.max(0, write5m) * 1.25 +
    write1h * 2 +
    Number(u.cache_read_input_tokens ?? 0) * 0.1;
  return units * MODEL_WEIGHT(model);
}

function listLogs(dir, since, out = []) {
  let entries = [];
  try { entries = readdirSync(dir, { withFileTypes: true }); } catch { return out; }
  for (const e of entries) {
    const p = path.join(dir, e.name);
    if (e.isDirectory()) listLogs(p, since, out);
    else if (e.name.endsWith(".jsonl")) { try { if (statSync(p).mtimeMs >= since) out.push(p); } catch { /* skip */ } }
  }
  return out;
}

function collect(nowMs) {
  const since = nowMs - SCAN_MS;
  const byId = new Map();
  for (const f of listLogs(logsRoot, since)) {
    let text = "";
    try { text = readFileSync(f, "utf8"); } catch { continue; }
    for (const line of text.split("\n")) {
      if (!line.includes('"usage"')) continue;
      let o; try { o = JSON.parse(line); } catch { continue; }
      if (o.type !== "assistant" || !o.message?.usage) continue;
      const t = Date.parse(o.timestamp ?? "");
      if (!Number.isFinite(t) || t < since || t > nowMs) continue;
      const id = o.message.id || o.requestId || `${f}:${t}`;
      byId.set(id, { t, w: weigh(o.message.usage, o.message.model) }); // last line per id has final usage
    }
  }
  return [...byId.values()].sort((a, b) => a.t - b.t);
}

function windows(events) {
  const ws = [];
  for (const e of events) {
    const cur = ws[ws.length - 1];
    if (!cur || e.t >= cur.start + WINDOW_MS) ws.push({ start: e.t, end: e.t + WINDOW_MS, units: e.w, n: 1 });
    else { cur.units += e.w; cur.n++; }
  }
  return ws;
}

const windowAt = (ws, t) => ws.find((w) => t >= w.start && t < w.end) ?? null;

function readJson(p) { try { return JSON.parse(readFileSync(p, "utf8")); } catch { return null; } }
function writeAtomic(p, obj) {
  mkdirSync(path.dirname(p), { recursive: true });
  const tmp = `${p}.${process.pid}.tmp`;
  writeFileSync(tmp, JSON.stringify(obj, null, 2));
  renameSync(tmp, p);
}

function estimate(nowMs = Date.now()) {
  const cal = readJson(calFile);
  const ws = windows(collect(nowMs));
  const cur = windowAt(ws, nowMs);
  const capacity = Number(cal?.capacityUnits);
  const pct = cur && Number.isFinite(capacity) && capacity > 0 ? (cur.units / capacity) * 100 : cur ? null : 0;
  return { ws, cur, capacity, pct, cal };
}

function writeSnapshot(nowMs = Date.now()) {
  const { cur, pct, cal } = estimate(nowMs);
  // Never overwrite a fresh EXACT snapshot written by the status line (terminal CLI).
  const existing = readJson(snapFile);
  if (existing && existing.source !== "estimate" && nowMs - Date.parse(existing.recordedAt ?? "") < 10 * 60 * 1000) return existing;
  const snap = {
    recordedAt: new Date(nowMs).toISOString(),
    source: "estimate",
    calibrated: Boolean(cal),
    five_hour: pct === null ? null : { used_percentage: Math.round(pct * 10) / 10, resets_at: cur ? Math.floor(cur.end / 1000) : null },
    window: cur ? { start: new Date(cur.start).toISOString(), end: new Date(cur.end).toISOString(), replies: cur.n } : null,
  };
  writeAtomic(snapFile, snap);
  return snap;
}

const args = process.argv.slice(2);
const argVal = (k) => { const i = args.indexOf(k); return i >= 0 ? args[i + 1] : undefined; };

if (args.includes("--calibrate")) {
  const pct = Number(argVal("--calibrate"));
  const at = argVal("--at") ? Date.parse(argVal("--at")) : Date.now();
  if (!(pct > 0 && pct <= 100) || !Number.isFinite(at)) { console.error("usage: --calibrate <1-100> [--at ISO-8601]"); process.exit(1); }
  const ws = windows(collect(at));
  const w = windowAt(ws, at);
  if (!w) { console.error("no activity window found at that time"); process.exit(1); }
  const cal = { capacityUnits: w.units / (pct / 100), calibratedAt: new Date().toISOString(), observedPercent: pct, observedAt: new Date(at).toISOString(), windowStart: new Date(w.start).toISOString() };
  writeAtomic(calFile, cal);
  console.log(`calibrated: ${pct}% at ${cal.observedAt} = ${Math.round(w.units)} units in window from ${cal.windowStart} -> capacity ${Math.round(cal.capacityUnits)} units`);
  process.exit(0);
}
if (args.includes("--report")) {
  const { ws, cur, pct, cal } = estimate();
  for (const w of ws.slice(-4)) console.log(`window ${new Date(w.start).toISOString()} -> ${new Date(w.end).toISOString()}  replies ${w.n}  units ${Math.round(w.units)}`);
  console.log(cal ? `calibration: ${cal.observedPercent}% at ${cal.observedAt}` : "calibration: NONE (run --calibrate)");
  console.log(cur ? `current window ends ${new Date(cur.end).toISOString()}; estimate ${pct === null ? "unknown (no calibration)" : pct.toFixed(1) + "%"}` : "no active window (limit reset): 0%");
  process.exit(0);
}
if (args.includes("--daemon")) {
  // Single instance: if the pid in the pid file is alive, exit.
  const old = Number(readJson(pidFile)?.pid);
  if (old) { try { process.kill(old, 0); process.exit(0); } catch { /* stale */ } }
  writeAtomic(pidFile, { pid: process.pid, startedAt: new Date().toISOString() });
  const tick = () => { try { writeSnapshot(); } catch { /* keep running */ } };
  tick();
  setInterval(tick, 60 * 1000);
} else {
  writeSnapshot();
}
