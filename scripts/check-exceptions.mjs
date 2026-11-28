// "exception expiry" gate (called by scripts/ci.sh and scripts/ci.ps1).
// Reads docs/exceptions.json (authoritative dates for docs/REVIEW-GATES.md section 5) and
//   - FAILS when today (UTC) is after `expires` and the `stillPresent` check still matches;
//   - FAILS on an invalid file, an unknown check type, or a mismatch with the approved ids / expiry dates in section 5;
//   - WARNS within 14 days of `expires` or `nextReview` (and when `nextReview` is overdue).
// Warnings are written to artifacts/exceptions-warnings.txt (printed after the CI summary table) and, in GitHub
// Actions, appended to $GITHUB_STEP_SUMMARY.
// ALIAS_EXCEPTIONS_TODAY=YYYY-MM-DD overrides today's date. It exists ONLY for the gate's negative tests and must never
// be set in CI; the gate prints a loud notice when it is used.
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const WARN_DAYS = 14;
const DATE = /^\d{4}-\d{2}-\d{2}$/;
const errors = [];
const warnings = [];
const lines = [];

const override = process.env.ALIAS_EXCEPTIONS_TODAY;
if (override !== undefined && !DATE.test(override)) {
  console.error(`ALIAS_EXCEPTIONS_TODAY must be YYYY-MM-DD, got '${override}'`);
  process.exit(1);
}
// Real calendar dates only (Date.parse accepts nothing else here; "2026-13-01" would otherwise read as NaN = never expiring).
const realDate = (s) => {
  if (!DATE.test(s ?? "")) return false;
  const t = Date.parse(`${s}T00:00:00Z`);
  return Number.isFinite(t) && new Date(t).toISOString().slice(0, 10) === s;
};
if (override !== undefined && !realDate(override)) {
  console.error(`ALIAS_EXCEPTIONS_TODAY is not a real calendar date: '${override}'`);
  process.exit(1);
}
// Test-only override: refused in any CI environment, whatever value CI has (a workflow cannot re-enable it with CI=false).
if (
  override !== undefined &&
  (process.env.CI !== undefined || process.env.GITHUB_ACTIONS !== undefined)
) {
  console.error(
    "ALIAS_EXCEPTIONS_TODAY is a test-only override and is refused in CI (CI or GITHUB_ACTIONS is set)",
  );
  process.exit(1);
}
const today = override ?? new Date().toISOString().slice(0, 10);
if (override) console.log(`!!! DATE OVERRIDE IN USE (test only): today = ${today}`);

const days = (from, to) =>
  Math.round((Date.parse(`${to}T00:00:00Z`) - Date.parse(`${from}T00:00:00Z`)) / 86400000);

let data;
try {
  data = JSON.parse(fs.readFileSync(path.join(root, "docs/exceptions.json"), "utf8"));
} catch (error) {
  console.error(`cannot read docs/exceptions.json: ${error.message}`);
  process.exit(1);
}

function stillPresent(check, id) {
  if (!check) return true; // no automatic check: treated as still present
  if (
    check.type !== "file-contains" ||
    typeof check.file !== "string" ||
    typeof check.pattern !== "string"
  ) {
    errors.push(`${id}: unsupported stillPresent check ${JSON.stringify(check)}`);
    return true;
  }
  const file = path.join(root, check.file);
  if (!fs.existsSync(file)) return false;
  return new RegExp(check.pattern, "m").test(fs.readFileSync(file, "utf8"));
}

const entries = Array.isArray(data.exceptions) ? data.exceptions : [];
if (entries.length === 0) errors.push("docs/exceptions.json has no exceptions array");
for (const e of entries) {
  const id = e.id ?? "?";
  if (!/^EX-\d{2,}$/.test(id)) errors.push(`invalid id '${id}'`);
  for (const field of ["title", "approver"])
    if (typeof e[field] !== "string" || !e[field]) errors.push(`${id}: missing ${field}`);
  if (!realDate(e.approved)) errors.push(`${id}: 'approved' must be a real YYYY-MM-DD date`);
  if (e.expires !== null && !realDate(e.expires))
    errors.push(`${id}: 'expires' must be a real YYYY-MM-DD date or null`);
  if (e.nextReview !== undefined && !realDate(e.nextReview))
    errors.push(`${id}: 'nextReview' must be a real YYYY-MM-DD date`);

  const present = stillPresent(e.stillPresent, id);
  let status = "ok";
  if (e.expires && realDate(e.expires)) {
    const left = days(today, e.expires);
    if (left < 0 && present) {
      status = "EXPIRED";
      errors.push(
        `${id} expired on ${e.expires} and the issue is still present (${e.title}) — remediate or obtain a new owner decision`,
      );
    } else if (left < 0) {
      status = "expired, resolved";
      warnings.push(
        `${id} expired on ${e.expires}; the issue is no longer present — remove the exception`,
      );
    } else if (left <= WARN_DAYS) {
      status = `expires in ${left} day(s)`;
      warnings.push(`${id} expires on ${e.expires} (in ${left} day(s)): ${e.title}`);
    } else {
      status = `valid until ${e.expires} (${left} days)`;
    }
  } else {
    status = "no expiry";
  }
  if (e.nextReview && realDate(e.nextReview)) {
    const left = days(today, e.nextReview);
    if (left < 0) warnings.push(`${id} review overdue since ${e.nextReview}: ${e.title}`);
    else if (left <= WARN_DAYS)
      warnings.push(`${id} review due on ${e.nextReview} (in ${left} day(s))`);
    status += `; next review ${e.nextReview}`;
  }
  lines.push(
    `${id.padEnd(6)} ${status.padEnd(48)} present: ${present ? "yes" : "no "}  ${e.title}`,
  );
}

// Consistency with docs/REVIEW-GATES.md section 5: the same approved ids, and each expiry date in its row.
const gates = fs.readFileSync(path.join(root, "docs/REVIEW-GATES.md"), "utf8");
const section = (gates.split(/^## 5\. /m)[1] ?? "").split(/^## /m)[0];
const approvedRows = new Map();
for (const row of section.split("\n")) {
  const match = row.match(/^\| (EX-\d+) \(approved/);
  if (match) approvedRows.set(match[1], row);
}
if (approvedRows.size === 0) errors.push("no approved exceptions found in docs/REVIEW-GATES.md §5");
const ids = new Set(entries.map((e) => e.id));
for (const id of approvedRows.keys())
  if (!ids.has(id))
    errors.push(`${id} is approved in REVIEW-GATES §5 but missing from docs/exceptions.json`);
for (const e of entries) {
  const row = approvedRows.get(e.id);
  if (!row) errors.push(`${e.id} is in docs/exceptions.json but not approved in REVIEW-GATES §5`);
  else {
    // Compare against the Expiry column (last column) only: its first date must equal 'expires';
    // a null 'expires' requires the column to say none / standing / no expiry.
    const cells = row.split("|").map((c) => c.trim());
    const expiryCell = (cells[cells.length - 2] ?? "").replace(/\*/g, "");
    const firstDate = (expiryCell.match(/\d{4}-\d{2}-\d{2}/) ?? [])[0];
    if (e.expires) {
      if (firstDate !== e.expires)
        errors.push(
          `${e.id}: Expiry column '${expiryCell}' does not start with ${e.expires} (docs/exceptions.json)`,
        );
    } else if (!/^(none|no expiry|standing)(?![a-z])/i.test(expiryCell)) {
      errors.push(
        `${e.id}: docs/exceptions.json has no expiry but the REVIEW-GATES §5 Expiry column says '${expiryCell}'`,
      );
    }
  }
}

console.log(
  `today (UTC): ${today}; ${entries.length} exception(s); warning window ${WARN_DAYS} days`,
);
for (const line of lines) console.log(`  ${line}`);
for (const w of warnings) console.log(`WARN: ${w}`);
for (const e of errors) console.log(`FAIL: ${e}`);

fs.mkdirSync(path.join(root, "artifacts"), { recursive: true });
fs.writeFileSync(
  path.join(root, "artifacts/exceptions-warnings.txt"),
  warnings.map((w) => `WARN: ${w}\n`).join(""),
);
if (process.env.GITHUB_STEP_SUMMARY) {
  const summary = [
    "## Exception expiry",
    "",
    ...lines.map((l) => `- \`${l}\``),
    ...warnings.map((w) => `- **WARN:** ${w}`),
    ...errors.map((e) => `- **FAIL:** ${e}`),
    "",
  ];
  fs.appendFileSync(process.env.GITHUB_STEP_SUMMARY, summary.join("\n"));
}
process.exit(errors.length === 0 ? 0 : 1);
