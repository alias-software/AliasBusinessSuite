#!/usr/bin/env node
// PreToolUse hook for Context7 MCP tools (third-party hosted documentation service, Upstash).
// Owner condition (D-03): Context7 must never receive proprietary code, credentials or customer data.
// Allowed: short library names, library ids and short topic phrases. Everything else is denied.
const raw = await new Promise((resolve) => {
  let d = "";
  process.stdin.on("data", (c) => (d += c));
  process.stdin.on("end", () => resolve(d));
});
function deny(reason) {
  process.stdout.write(JSON.stringify({
    hookSpecificOutput: { hookEventName: "PreToolUse", permissionDecision: "deny", permissionDecisionReason: `[alias guard-context7] ${reason}. Send only a library name, library id or a short topic phrase (no code, config, data or secrets).` },
  }));
  process.exit(0);
}
let input;
try { input = JSON.parse(raw || "{}"); } catch { deny("unreadable hook input"); }
const values = [];
(function walk(v) {
  if (typeof v === "string") values.push(v);
  else if (Array.isArray(v)) v.forEach(walk);
  else if (v && typeof v === "object") Object.values(v).forEach(walk);
})(input?.tool_input ?? {});

for (const s of values) {
  if (s.length > 200) deny("query text is longer than 200 characters");
  if (/[\r\n]/.test(s)) deny("multi-line text looks like code");
  if (/[{};]|=>|<\/?[a-z][^>]*>|\b(class|function|import|using|namespace|public|private|SELECT|INSERT|var|const|let)\s/i.test(s) && !/^\/[\w.-]+\/[\w.-]+(\/[\w.-]+)?$/.test(s)) deny("text looks like source code");
  if (/(password|passwd|pwd|secret|token|apikey|api_key|connectionstring|BEGIN [A-Z ]*PRIVATE KEY)\s*[:=]/i.test(s) || /\b(gh[pousr]_|sk-|AKIA)[A-Za-z0-9]/.test(s)) deny("text looks like a credential");
  if (/[\w.+-]+@[\w-]+\.[\w.]+/.test(s)) deny("text contains an email address");
  if (/\b\d{15}\b/.test(s)) deny("text contains a 15-digit identifier (possible ICE)");
}
process.exit(0);
