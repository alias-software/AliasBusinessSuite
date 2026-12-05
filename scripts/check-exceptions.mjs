// "exception expiry" gate (called by scripts/ci.sh and scripts/ci.ps1).
// Reads docs/exceptions.json (authoritative dates for docs/REVIEW-GATES.md section 5) and
//   - FAILS when today (UTC) is after `expires` and the `stillPresent` check still matches;
//   - FAILS on an invalid file, an unknown check type, or a mismatch with the approved ids / expiry dates in section 5;
//   - WARNS within 14 days of `expires` or `nextReview` (and when `nextReview` is overdue);
//   - FAILS when .trivyignore.yaml suppresses anything not declared by an approved, unexpired exception
//     (`trivyIgnore`), or when any other Trivy ignore mechanism is present (see the guard section below).
//     `--trivy-ignore` runs only that guard (used by the Trivy gate step right before it applies the file).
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

// ------------------------------------------------------------------------------------------------
// Trivy ignore-file guard (EX-04). .trivyignore.yaml is read ONLY by the HIGH,CRITICAL step of the
// "trivy vulnerabilities" gate. It may suppress only what an approved (REVIEW-GATES §5), unexpired, temporary
// exception declares in `trivyIgnore` ({id, purl} or a list), for that exact package version, and no longer than
// the end of the exception's expiry day. Any other ignore mechanism fails.
const TRIVY_IGNORE_FILE = ".trivyignore.yaml";
const TRIVY_IGNORE_MOUNT = "/ignore/trivyignore.yaml"; // container path used by the gate step in both CI scripts
const EXACT_PURL = /^pkg:[a-z][a-z0-9.+-]*\/[^\s@?#]+@[A-Za-z0-9][A-Za-z0-9._+-]*$/;
const VULN_ID = /^(CVE-\d{4}-\d{4,}|GHSA(-[23456789cfghjmpqrvwx]{4}){3})$/;
const trivyLines = [];
const ignoreErrors = []; // also merged into errors (gate "exception expiry")
let ignoreItemCount = 0;

const declaredIgnores = new Map(); // vulnerability id -> [{ exception, purl }]
for (const e of entries) {
  if (e.trivyIgnore === undefined) continue;
  const id = e.id ?? "?";
  const decls = Array.isArray(e.trivyIgnore) ? e.trivyIgnore : [e.trivyIgnore];
  if (decls.length === 0) ignoreErrors.push(`${id}: empty trivyIgnore`);
  if (!e.expires || !realDate(e.expires))
    ignoreErrors.push(
      `${id}: trivyIgnore is allowed only for a temporary exception with an expiry date`,
    );
  for (const d of decls) {
    if (!d || typeof d.id !== "string" || !VULN_ID.test(d.id) || typeof d.purl !== "string") {
      ignoreErrors.push(
        `${id}: trivyIgnore entries need a CVE/GHSA 'id' and a 'purl': ${JSON.stringify(d)}`,
      );
      continue;
    }
    if (!EXACT_PURL.test(d.purl))
      ignoreErrors.push(
        `${id}: trivyIgnore purl '${d.purl}' is not an exact versioned package URL`,
      );
    const list = declaredIgnores.get(d.id) ?? [];
    list.push({ exception: e, purl: d.purl });
    declaredIgnores.set(d.id, list);
  }
}

// Strict reader for the only accepted layout (no YAML library; anything else is rejected, so the file cannot
// carry other sections, path-wide entries or multi-line tricks):
//   vulnerabilities:
//     - id: <CVE/GHSA id>
//       purls:
//         - <exact purl>
//       expired_at: <YYYY-MM-DD or YYYY-MM-DDTHH:MM:SSZ>
//       statement: "<text naming the exception id>"
function readTrivyIgnore(text) {
  const items = [];
  const fail = (n, msg) => ignoreErrors.push(`${TRIVY_IGNORE_FILE}:${n}: ${msg}`);
  const unquote = (v) => v.replace(/^"([^"\\]*)"$/, "$1").replace(/^'([^']*)'$/, "$1");
  let section = false;
  let item = null;
  let inPurls = false;
  const setOnce = (n, key, value) => {
    if (item[key] !== undefined) fail(n, `duplicate key '${key}'`);
    item[key] = value;
  };
  text
    .replace(/^\uFEFF/, "")
    .split(/\r?\n/)
    .forEach((raw, i) => {
      const n = i + 1;
      let m;
      if (/^\s*(#.*)?$/.test(raw)) return;
      if (raw.includes("\t")) return fail(n, "tab character");
      if (raw === "vulnerabilities:") {
        if (section) fail(n, "duplicate 'vulnerabilities:' section");
        section = true;
        return;
      }
      if (!section || /^\S/.test(raw))
        return fail(n, "only one top-level 'vulnerabilities:' list is allowed");
      if ((m = raw.match(/^ {2}- id: (\S+)$/))) {
        item = { line: n, id: unquote(m[1]), purls: undefined };
        items.push(item);
        inPurls = false;
        return;
      }
      if (!item) return fail(n, "expected '  - id: <vulnerability id>'");
      if (raw === "    purls:") {
        setOnce(n, "purls", []);
        inPurls = true;
        return;
      }
      if (inPurls && (m = raw.match(/^ {6}- (\S+)$/))) {
        item.purls.push(unquote(m[1]));
        return;
      }
      inPurls = false;
      if ((m = raw.match(/^ {4}expired_at: (\S+)$/))) return setOnce(n, "expiredAt", unquote(m[1]));
      if ((m = raw.match(/^ {4}statement: "([^"\\]+)"$/))) return setOnce(n, "statement", m[1]);
      fail(
        n,
        "unsupported line (allowed: id, purls list, expired_at, double-quoted one-line statement)",
      );
    });
  return items;
}

const ignorePath = path.join(root, TRIVY_IGNORE_FILE);
if (fs.existsSync(ignorePath)) {
  const seen = new Set();
  const items = readTrivyIgnore(fs.readFileSync(ignorePath, "utf8"));
  ignoreItemCount = items.length;
  for (const item of items) {
    const where = `${TRIVY_IGNORE_FILE}:${item.line} ${item.id}`;
    if (seen.has(item.id)) ignoreErrors.push(`${where}: duplicate entry`);
    seen.add(item.id);
    const decls = declaredIgnores.get(item.id) ?? [];
    if (decls.length === 0) {
      ignoreErrors.push(
        `${where}: not declared in the trivyIgnore of any approved exception (docs/exceptions.json)`,
      );
      continue;
    }
    const owners = [...new Set(decls.map((d) => d.exception))];
    const exceptionIds = owners.map((o) => o.id).join(", ");
    for (const owner of owners) {
      if (!approvedRows.has(owner.id))
        ignoreErrors.push(`${where}: ${owner.id} is not approved in REVIEW-GATES §5`);
      if (owner.expires && realDate(owner.expires) && days(today, owner.expires) < 0)
        ignoreErrors.push(`${where}: ${owner.id} expired on ${owner.expires} — remove the entry`);
    }
    if (!Array.isArray(item.purls) || item.purls.length === 0)
      ignoreErrors.push(
        `${where}: no purls (an id-only entry would suppress every package and version)`,
      );
    for (const purl of item.purls ?? []) {
      if (!EXACT_PURL.test(purl))
        ignoreErrors.push(`${where}: purl '${purl}' is not an exact versioned package URL`);
      else if (!decls.some((d) => d.purl === purl))
        ignoreErrors.push(`${where}: purl '${purl}' is not the one declared by ${exceptionIds}`);
    }
    // Trivy stops applying an entry at expired_at; a date without time means 00:00:00 UTC of that day.
    const at = item.expiredAt;
    const instant = /^\d{4}-\d{2}-\d{2}(T\d{2}:\d{2}:\d{2}Z)?$/.test(at ?? "")
      ? Date.parse(at.length === 10 ? `${at}T00:00:00Z` : at)
      : NaN;
    if (at === undefined) ignoreErrors.push(`${where}: missing expired_at`);
    else if (!Number.isFinite(instant) || !realDate(at.slice(0, 10)))
      ignoreErrors.push(
        `${where}: expired_at '${at}' must be YYYY-MM-DD or YYYY-MM-DDTHH:MM:SSZ (UTC)`,
      );
    else
      for (const owner of owners) {
        const limit = Date.parse(`${owner.expires}T23:59:59Z`);
        if (!Number.isFinite(limit) || instant > limit)
          ignoreErrors.push(
            `${where}: expired_at ${at} is later than the end of ${owner.id}'s expiry day (${owner.expires})`,
          );
      }
    if (!item.statement) ignoreErrors.push(`${where}: missing statement`);
    else if (!owners.some((o) => item.statement.includes(o.id)))
      ignoreErrors.push(`${where}: statement must name the exception (${exceptionIds})`);
    trivyLines.push(`${item.id} ${(item.purls ?? []).join(" ")} until ${at} (${exceptionIds})`);
  }
}

// No other ignore mechanism: no other .trivyignore* file or Rego ignore policy in the repository, no
// ignore/VEX keys in trivy.yaml, and in the CI scripts and workflows only `--ignorefile=` (disabled) plus,
// in each CI script, at most one gate-step use of the mounted file.
const SKIP_DIRS = new Set([
  "node_modules",
  ".git",
  "artifacts",
  "bin",
  "obj",
  "dist",
  "coverage",
  ".vs",
]);
function walk(dir, rel) {
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const relPath = rel ? `${rel}/${entry.name}` : entry.name;
    if (entry.isDirectory()) {
      if (!SKIP_DIRS.has(entry.name) && relPath !== ".claude/worktrees")
        walk(path.join(dir, entry.name), relPath);
    } else if (relPath !== TRIVY_IGNORE_FILE && /^\.trivyignore/i.test(entry.name)) {
      ignoreErrors.push(
        `${relPath}: Trivy ignore files other than ${TRIVY_IGNORE_FILE} are not allowed`,
      );
    } else if (/\.rego$/i.test(entry.name)) {
      ignoreErrors.push(`${relPath}: Rego policy files (Trivy ignore policies) are not allowed`);
    }
  }
}
walk(root, "");
const trivyConfig = path.join(root, "trivy.yaml");
if (fs.existsSync(trivyConfig))
  fs.readFileSync(trivyConfig, "utf8")
    .split(/\r?\n/)
    .forEach((line, i) => {
      if (/^\s*(-\s*)?["']?[\w.-]*(ignore|vex|suppress)[\w.-]*["']?\s*:/i.test(line))
        ignoreErrors.push(
          `trivy.yaml:${i + 1}: ignore/VEX settings are not allowed ('${line.trim()}')`,
        );
    });
const workflowDir = path.join(root, ".github/workflows");
const ciFiles = [
  "scripts/ci.sh",
  "scripts/ci.ps1",
  ...(fs.existsSync(workflowDir)
    ? fs
        .readdirSync(workflowDir)
        .filter((f) => /\.ya?ml$/i.test(f))
        .map((f) => `.github/workflows/${f}`)
    : []),
];
for (const rel of ciFiles) {
  const file = path.join(root, rel);
  if (!fs.existsSync(file)) continue;
  const text = fs.readFileSync(file, "utf8");
  const forbidden = text.match(
    /--ignore-(policy|unfixed|status)|--vex\b|\bTRIVY_(IGNOREFILE|IGNORE_POLICY|IGNORE_UNFIXED|IGNORE_STATUS|VEX)\b/gi,
  );
  if (forbidden)
    ignoreErrors.push(
      `${rel}: forbidden Trivy ignore mechanism(s): ${[...new Set(forbidden)].join(", ")}`,
    );
  let gateUses = 0;
  for (const m of text.matchAll(/--ignorefile(=?)([^\s'"`)]*)/g)) {
    if (m[1] === "=" && m[2] === "") continue; // ignore files disabled
    if (m[1] === "=" && m[2] === TRIVY_IGNORE_MOUNT && rel.startsWith("scripts/")) gateUses++;
    else
      ignoreErrors.push(
        `${rel}: unexpected '${m[0]}' (only --ignorefile= or the gate step's ${TRIVY_IGNORE_MOUNT})`,
      );
  }
  if (rel.startsWith("scripts/") && gateUses > 1)
    ignoreErrors.push(
      `${rel}: ${TRIVY_IGNORE_MOUNT} is used ${gateUses} times (only the HIGH,CRITICAL gate step)`,
    );
}
errors.push(...ignoreErrors);

const ignoreSummary = `trivy ignore file ${TRIVY_IGNORE_FILE}: ${
  fs.existsSync(ignorePath) ? `${ignoreItemCount} entry(ies)` : "absent"
}`;
// `--trivy-ignore`: only the ignore-file guard, run by the HIGH,CRITICAL step of the "trivy vulnerabilities" gate
// right before it applies the file (no warnings file, no job summary).
if (process.argv.includes("--trivy-ignore")) {
  console.log(`today (UTC): ${today}; ${ignoreSummary}`);
  for (const line of trivyLines) console.log(`  ${line}`);
  for (const e of ignoreErrors) console.log(`FAIL: ${e}`);
  process.exit(ignoreErrors.length === 0 ? 0 : 1);
}

console.log(
  `today (UTC): ${today}; ${entries.length} exception(s); warning window ${WARN_DAYS} days`,
);
for (const line of lines) console.log(`  ${line}`);
console.log(ignoreSummary);
for (const line of trivyLines) console.log(`  ${line}`);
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
    ...trivyLines.map((l) => `- Trivy ignore (HIGH,CRITICAL gate step only): \`${l}\``),
    ...warnings.map((w) => `- **WARN:** ${w}`),
    ...errors.map((e) => `- **FAIL:** ${e}`),
    "",
  ];
  fs.appendFileSync(process.env.GITHUB_STEP_SUMMARY, summary.join("\n"));
}
process.exit(errors.length === 0 ? 0 : 1);
