#!/usr/bin/env node
// Usage ESTIMATOR for the 5-hour session limit (owner request 2026-11-28).
// The VS Code panel never runs the status line, so the exact percentage is not available to hooks.
// This script estimates it from Claude Code's own local session logs (~/.claude/projects/**/*.jsonl):
//   * every assistant reply records model + token usage; replies are de-duplicated by message id;
//   * tokens are weighted roughly by relative price (output > input > cache write > cache read; Opus > Sonnet > Haiku);
//   * 5-hour windows are ANCHORED on real reset times whenever they are known: Claude Code logs every
//     limit error ("You've hit your 5-hour limit · resets 8:30pm (Africa/Casablanca)") as a synthetic
//     assistant message, and the owner can add anchors by hand (--anchor-reset). Without an anchor a
//     window starts at the first local reply after the previous window ended (it may really have started
//     earlier: claude.ai, the desktop app and Remote Control share the quota and are invisible here);
//   * every limit error is also a calibration point (100% at that moment). Manual points can be added
//     (--calibrate). Capacity = the LOWEST capacity among points of the last 7 days (conservative: invisible
//     usage makes local units at 100% smaller, so the estimate errs towards pausing early);
//   * while a logged limit is in force (before its reset) the estimate is at least 100%.
// It reads only local log files: no credentials, no network. Output: .claude/state/usage.json
// (same shape as the status line snapshot, plus source:"estimate"), which usage-guard.mjs reads.
//
// Usage:
//   node usage-estimator.mjs --once                      compute and write the snapshot
//   node usage-estimator.mjs --daemon                    loop every 60 s (single instance via pid file)
//   node usage-estimator.mjs --calibrate 93 [--at ISO]   add a manual calibration point (default --at = now)
//   node usage-estimator.mjs --anchor-reset ISO          add a known window END (reset instant)
//   node usage-estimator.mjs --report                    print windows, anchors, points and the estimate
// Test overrides: ALIAS_NOW_MS (clock), ALIAS_CLAUDE_PROJECTS (log root), CLAUDE_PROJECT_DIR (state dir).
import { readFileSync, writeFileSync, renameSync, mkdirSync, readdirSync, statSync } from "node:fs";
import path from "node:path";
import os from "node:os";

const WINDOW_MS = 5 * 60 * 60 * 1000;
const SCAN_MS = 30 * 60 * 60 * 1000; // look back 30 h to rebuild window boundaries
const CAL_LOOKBACK_MS = 7 * 24 * 60 * 60 * 1000;
const projectDir = process.env.CLAUDE_PROJECT_DIR || path.resolve(path.dirname(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, "$1")), "..", "..");
const stateDir = path.join(projectDir, ".claude", "state");
const snapFile = path.join(stateDir, "usage.json");
const calFile = path.join(stateDir, "usage-calibration.json");
const pidFile = path.join(stateDir, "usage-estimator.pid");
const logsRoot = process.env.ALIAS_CLAUDE_PROJECTS || path.join(os.homedir(), ".claude", "projects");
const clock = () => Number(process.env.ALIAS_NOW_MS || Date.now());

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

// "resets 8:30pm (Africa/Casablanca)" -> the first instant at or after the error whose wall clock in that
// zone is 20:30 (searched minute by minute over 5 h 5 min; null if none or the zone is unknown).
const LIMIT_RE = /hit your (?:session|5-hour) limit.{0,16}?resets (\d{1,2})(?::(\d{2}))?\s*(am|pm)\s*\(([A-Za-z0-9_\/+-]+)\)/i;
export function resolveReset(errorMs, hour12, minute, ampm, tz) {
  const h = (Number(hour12) % 12) + (/pm/i.test(ampm) ? 12 : 0);
  const want = `${String(h).padStart(2, "0")}:${String(Number(minute || 0)).padStart(2, "0")}`;
  let fmt;
  try { fmt = new Intl.DateTimeFormat("en-GB", { timeZone: tz, hour: "2-digit", minute: "2-digit", hourCycle: "h23" }); } catch { return null; }
  const first = Math.ceil(errorMs / 60000) * 60000;
  for (let k = 0; k <= 305; k++) {
    const t = first + k * 60000;
    if (fmt.format(new Date(t)) === want) return t;
  }
  return null;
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
  const hits = new Map(); // reset instant -> earliest error time
  for (const f of listLogs(logsRoot, since)) {
    let text = "";
    try { text = readFileSync(f, "utf8"); } catch { continue; }
    for (const line of text.split("\n")) {
      const isUsage = line.includes('"usage"');
      const isLimit = line.includes("isApiErrorMessage") && line.includes("limit");
      if (!isUsage && !isLimit) continue;
      let o; try { o = JSON.parse(line); } catch { continue; }
      if (o.type !== "assistant") continue;
      const t = Date.parse(o.timestamp ?? "");
      if (!Number.isFinite(t) || t < since || t > nowMs) continue;
      // Only Claude Code's own synthetic error messages count: quoted text in tool output never does.
      if (o.isApiErrorMessage === true && o.message?.model === "<synthetic>") {
        const m = line.match(LIMIT_RE);
        const end = m && resolveReset(t, m[1], m[2], m[3], m[4]);
        if (end && (!hits.has(end) || hits.get(end) > t)) hits.set(end, t);
        continue;
      }
      if (!o.message?.usage) continue;
      const id = o.message.id || o.requestId || `${f}:${t}`;
      byId.set(id, { t, w: weigh(o.message.usage, o.message.model) }); // last line per id has final usage
    }
  }
  return {
    events: [...byId.values()].sort((a, b) => a.t - b.t),
    hits: [...hits.entries()].map(([end, at]) => ({ end, at })).sort((a, b) => a.at - b.at),
  };
}

// Anchors are window END instants. An event inside [anchor - 5h, anchor) belongs to that window; an
// unanchored window is cut short where a later anchored window begins.
function windows(events, anchors) {
  const as = [...new Set(anchors)].sort((a, b) => a - b);
  const ws = [];
  for (const e of events) {
    const cur = ws[ws.length - 1];
    if (cur && e.t >= cur.start && e.t < cur.end) { cur.units += e.w; cur.n++; continue; }
    const a = as.find((x) => x - WINDOW_MS <= e.t && e.t < x);
    let w;
    if (a) w = { start: a - WINDOW_MS, end: a, anchored: true };
    else {
      w = { start: e.t, end: e.t + WINDOW_MS, anchored: false };
      const next = as.find((x) => x - WINDOW_MS > e.t && x - WINDOW_MS < w.end);
      if (next) w.end = next - WINDOW_MS;
    }
    ws.push({ ...w, units: e.w, n: 1 });
  }
  return ws;
}

const windowAt = (ws, t) => ws.find((w) => t >= w.start && t < w.end) ?? null;
const unitsUpTo = (events, w, t) => events.reduce((s, e) => (e.t >= w.start && e.t <= t ? s + e.w : s), 0);

function readJson(p) { try { return JSON.parse(readFileSync(p, "utf8")); } catch { return null; } }
function writeAtomic(p, obj) {
  mkdirSync(path.dirname(p), { recursive: true });
  const tmp = `${p}.${process.pid}.tmp`;
  writeFileSync(tmp, JSON.stringify(obj, null, 2));
  renameSync(tmp, p);
}

// Calibration file v2: { version: 2, anchors: [{ end, note }], points: [{ at, pct, source, units, windowStart, windowEnd, capacityUnits }] }.
// A v1 file ({ capacityUnits, observedPercent, observedAt, windowStart }) is read as one manual point.
function loadCal() {
  const c = readJson(calFile);
  if (!c) return { version: 2, anchors: [], points: [] };
  if (c.version === 2) return { anchors: [], points: [], ...c };
  const legacy = Number.isFinite(Number(c.capacityUnits))
    ? [{ at: c.observedAt, pct: c.observedPercent, source: "manual-v1", windowStart: c.windowStart, capacityUnits: Number(c.capacityUnits) }]
    : [];
  return { version: 2, anchors: [], points: legacy };
}

function chooseCapacity(points, nowMs) {
  const valid = points.filter((p) => Number(p.capacityUnits) > 0);
  const recent = valid.filter((p) => nowMs - Date.parse(p.at) <= CAL_LOOKBACK_MS);
  const pool = recent.length ? recent : valid.slice(-1);
  if (!pool.length) return null;
  return pool.reduce((m, p) => (Number(p.capacityUnits) < Number(m.capacityUnits) ? p : m));
}

function estimate(nowMs = clock(), { persist = false } = {}) {
  const cal = loadCal();
  const { events, hits } = collect(nowMs);
  const anchors = [...cal.anchors.map((a) => Date.parse(a.end)).filter(Number.isFinite), ...hits.map((h) => h.end)];
  const ws = windows(events, anchors);

  // Every logged limit error becomes a 100% point (once).
  let added = 0;
  for (const h of hits) {
    const atIso = new Date(h.at).toISOString();
    if (cal.points.some((p) => p.source === "limit-hit" && Math.abs(Date.parse(p.at) - h.at) < 120000)) continue;
    const w = windowAt(ws, h.at) ?? { start: h.end - WINDOW_MS, end: h.end };
    const units = unitsUpTo(events, w, h.at);
    if (!(units > 0)) continue;
    cal.points.push({ at: atIso, pct: 100, source: "limit-hit", units: Math.round(units), windowStart: new Date(w.start).toISOString(), windowEnd: new Date(w.end).toISOString(), capacityUnits: units });
    added++;
  }
  if (added && persist) writeAtomic(calFile, { ...cal, version: 2 });

  const cur = windowAt(ws, nowMs);
  const chosen = chooseCapacity(cal.points, nowMs);
  const capacity = Number(chosen?.capacityUnits);
  let pct = cur && capacity > 0 ? (cur.units / capacity) * 100 : cur ? null : 0;
  // A logged limit error whose reset is still ahead means the limit is in force: at least 100%.
  const activeHit = hits.find((h) => h.at <= nowMs && nowMs < h.end);
  if (activeHit) pct = Math.max(pct ?? 0, 100);
  const resetsAt = activeHit ? activeHit.end : cur ? cur.end : null;
  return { ws, cur, capacity, chosen, pct, cal, hits, anchors, resetsAt, activeHit };
}

function writeSnapshot(nowMs = clock()) {
  const { cur, pct, chosen, resetsAt } = estimate(nowMs, { persist: true });
  // Never overwrite a fresh EXACT snapshot written by the status line (terminal CLI).
  const existing = readJson(snapFile);
  if (existing && existing.source !== "estimate" && nowMs - Date.parse(existing.recordedAt ?? "") < 10 * 60 * 1000) return existing;
  const snap = {
    recordedAt: new Date(nowMs).toISOString(),
    source: "estimate",
    calibrated: Boolean(chosen),
    five_hour: pct === null ? null : { used_percentage: Math.round(pct * 10) / 10, resets_at: resetsAt ? Math.floor(resetsAt / 1000) : null },
    window: cur ? { start: new Date(cur.start).toISOString(), end: new Date(cur.end).toISOString(), anchored: cur.anchored, replies: cur.n } : null,
  };
  writeAtomic(snapFile, snap);
  return snap;
}

const args = process.argv.slice(2);
const argVal = (k) => { const i = args.indexOf(k); return i >= 0 ? args[i + 1] : undefined; };
const iso = (t) => new Date(t).toISOString();

if (args.includes("--calibrate")) {
  const pct = Number(argVal("--calibrate"));
  const at = argVal("--at") ? Date.parse(argVal("--at")) : clock();
  if (!(pct > 0 && pct <= 100) || !Number.isFinite(at)) { console.error("usage: --calibrate <1-100> [--at ISO-8601]"); process.exit(1); }
  const cal = loadCal();
  const { events } = collect(at);
  const ws = windows(events, cal.anchors.map((a) => Date.parse(a.end)).filter(Number.isFinite));
  const w = windowAt(ws, at);
  if (!w) { console.error("no activity window found at that time"); process.exit(1); }
  const units = unitsUpTo(events, w, at);
  const p = { at: iso(at), pct, source: "manual", units: Math.round(units), windowStart: iso(w.start), windowEnd: iso(w.end), capacityUnits: units / (pct / 100) };
  cal.points.push(p);
  writeAtomic(calFile, { ...cal, version: 2 });
  console.log(`calibration point: ${pct}% at ${p.at} = ${p.units} units in window ${p.windowStart} -> ${p.windowEnd} -> capacity ${Math.round(p.capacityUnits)} units`);
  process.exit(0);
}
if (args.includes("--anchor-reset")) {
  const end = Date.parse(argVal("--anchor-reset") ?? "");
  if (!Number.isFinite(end)) { console.error("usage: --anchor-reset <ISO-8601 reset instant> [--note text]"); process.exit(1); }
  const cal = loadCal();
  if (!cal.anchors.some((a) => Date.parse(a.end) === end)) cal.anchors.push({ end: iso(end), note: argVal("--note") ?? "manual", addedAt: iso(clock()) });
  writeAtomic(calFile, { ...cal, version: 2 });
  console.log(`anchor: window ${iso(end - WINDOW_MS)} -> ${iso(end)}`);
  process.exit(0);
}
if (args.includes("--report")) {
  const { ws, cur, pct, chosen, cal, hits, resetsAt } = estimate(clock(), { persist: true });
  for (const w of ws.slice(-5)) console.log(`window ${iso(w.start)} -> ${iso(w.end)}  ${w.anchored ? "anchored" : "inferred"}  replies ${w.n}  units ${Math.round(w.units)}`);
  for (const h of hits) console.log(`limit error at ${iso(h.at)}, reset ${iso(h.end)}`);
  for (const p of cal.points) console.log(`point ${p.source} ${p.pct}% at ${p.at}: capacity ${Math.round(p.capacityUnits)}${p === chosen ? "  <- used" : ""}`);
  if (!chosen) console.log("calibration: NONE (run --calibrate or wait for a limit error)");
  console.log(cur || resetsAt ? `current window ends ${iso(resetsAt ?? cur.end)}; estimate ${pct === null ? "unknown (no calibration)" : pct.toFixed(1) + "%"}` : "no active window (limit reset): 0%");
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
} else if (args.includes("--once") || !args.length) {
  writeSnapshot();
}
