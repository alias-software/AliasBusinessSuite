// "exception expiry" gate and Trivy HIGH,CRITICAL evaluator (called by scripts/ci.sh and scripts/ci.ps1).
// Reads docs/exceptions.json (authoritative dates for docs/REVIEW-GATES.md section 5) and
//   - FAILS when today (UTC) is after `expires` and the `stillPresent` check still matches;
//   - FAILS on an invalid file, an unknown check type, or a mismatch with the approved ids / expiry dates in section 5;
//   - WARNS within 14 days of `expires` or `nextReview` (and when `nextReview` is overdue);
//   - FAILS on Trivy ignore mechanisms (ignore files, Rego policies, non-allow-listed trivy.yaml content, ignore or
//     filter options, Trivy's short -c/-s options, TRIVY_* settings in the CI scripts and workflows) — a guard against
//     accidental or common misuse.
// `--trivy-gate <trivy-vuln.json>`: the HIGH,CRITICAL step of the "trivy vulnerabilities" gate. Fails on every HIGH or
// CRITICAL finding whose exact (VulnerabilityID, PURL) pair is not declared in `trivyIgnore` of an approved,
// temporary, unexpired exception, or whose package is not a development dependency ("Dev": true) in the report; on
// any exception-register error; and when the report is malformed or does not cover every lock file. No Trivy
// ignore file is used.
// Warnings are written to artifacts/exceptions-warnings.txt (printed after the CI summary table) and, in GitHub
// Actions, appended to $GITHUB_STEP_SUMMARY.
// ALIAS_EXCEPTIONS_TODAY=YYYY-MM-DD overrides today's date. It exists ONLY for the gate's negative tests and must never
// be set in CI; the gate prints a loud notice when it is used. Self-test: node scripts/check-exceptions.test.mjs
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

// C0/C1 controls (except tab, LF, CR), U+2028/U+2029 and BOM: invisible line breaks that tools may read differently.
const CONTROL = /[\u0000-\u0008\u000B\u000C\u000E-\u001F\u007F-\u009F\u2028\u2029\uFEFF]/;
// Arguments: none, or exactly `--trivy-gate <report.json>`. Anything else is a usage error (exit 1).
const usageError = (message) => {
  console.error(
    `${message}\nusage: node scripts/check-exceptions.mjs [--trivy-gate <trivy-vuln.json>]`,
  );
  process.exit(1);
};
const argv = process.argv.slice(2);
let gateReport;
if (argv.length > 0) {
  if (argv[0].startsWith("--trivy-gate="))
    usageError(
      "'--trivy-gate=<path>' is not supported: pass the report path as a separate argument",
    );
  if (argv[0] !== "--trivy-gate") usageError(`unknown argument '${argv[0]}'`);
  if (argv.length < 2 || argv[1] === "" || argv[1].startsWith("-"))
    usageError("--trivy-gate needs a report path");
  if (argv.length > 2) usageError(`unknown argument '${argv[2]}'`);
  gateReport = argv[1];
}

let data;
try {
  const raw = fs.readFileSync(path.join(root, "docs/exceptions.json"), "utf8");
  if (CONTROL.test(raw)) throw new Error("contains control or line-separator characters");
  data = JSON.parse(raw);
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

const rawEntries = Array.isArray(data?.exceptions) ? data.exceptions : [];
if (rawEntries.length === 0) errors.push("docs/exceptions.json has no exceptions array");
const entries = rawEntries.filter((e) => e !== null && typeof e === "object" && !Array.isArray(e));
if (entries.length !== rawEntries.length)
  errors.push("docs/exceptions.json: every exception must be an object");
// Duplicate ids: the entries could disagree, so none of them is valid (and the register fails).
const idCount = new Map();
for (const e of entries) idCount.set(e.id, (idCount.get(e.id) ?? 0) + 1);
const duplicateIds = new Set([...idCount].filter(([, n]) => n > 1).map(([id]) => id));
for (const id of duplicateIds)
  errors.push(`duplicate exception id '${id}' in docs/exceptions.json`);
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
  if (!match) continue;
  if (approvedRows.has(match[1])) errors.push(`${match[1]}: more than one row in REVIEW-GATES §5`);
  approvedRows.set(match[1], row);
}
const expiryMatches = new Set(); // ids whose §5 Expiry column states exactly their 'expires' date (or none)
if (approvedRows.size === 0) errors.push("no approved exceptions found in docs/REVIEW-GATES.md §5");
const ids = new Set(entries.map((e) => e.id));
for (const id of approvedRows.keys())
  if (!ids.has(id))
    errors.push(`${id} is approved in REVIEW-GATES §5 but missing from docs/exceptions.json`);
for (const e of entries) {
  const row = approvedRows.get(e.id);
  if (!row) errors.push(`${e.id} is in docs/exceptions.json but not approved in REVIEW-GATES §5`);
  else {
    // Compare against the Expiry column (last column) only. With 'expires', the column must state exactly that
    // date: it starts with it and contains no other date (e.g. no "2026-12-14, extended to ..."). A null 'expires'
    // requires the column to say none / standing / no expiry.
    const cells = row.split("|").map((c) => c.trim());
    const expiryCell = (cells[cells.length - 2] ?? "").replace(/\*/g, "");
    const dates = expiryCell.match(/\d{4}-\d{2}-\d{2}/g) ?? [];
    if (e.expires) {
      if (expiryCell.startsWith(e.expires) && dates.length === 1) expiryMatches.add(e.id);
      else
        errors.push(
          `${e.id}: REVIEW-GATES §5 Expiry column '${expiryCell}' must state exactly ${e.expires} (docs/exceptions.json 'expires')`,
        );
    } else if (/^(none|no expiry|standing)(?![a-z])/i.test(expiryCell)) {
      expiryMatches.add(e.id);
    } else {
      errors.push(
        `${e.id}: docs/exceptions.json has no expiry but the REVIEW-GATES §5 Expiry column says '${expiryCell}'`,
      );
    }
  }
}

// ------------------------------------------------------------------------------------------------
// Accepted Trivy findings (none declared since EX-04 was closed on 2026-12-18). There is NO Trivy ignore file: Trivy always reports every finding,
// and `--trivy-gate <report.json>` (the HIGH,CRITICAL step of the "trivy vulnerabilities" gate) fails on every
// HIGH/CRITICAL finding unless its exact (VulnerabilityID, PkgIdentifier.PURL) pair is declared in `trivyIgnore`
// of an exception that is approved (exactly one REVIEW-GATES §5 row whose Expiry column states exactly its
// `expires` date), unique (no duplicate id), temporary (has `expires`) and not expired (valid through its
// `expires` UTC day). The gate also fails on any error of the exception register itself (it does not rely on the
// separate "exception expiry" gate having run).
const EXACT_PURL = /^pkg:[a-z][a-z0-9.+-]*\/[^\s@?#]+@[A-Za-z0-9][A-Za-z0-9._+-]*$/;
const VULN_ID = /^(CVE-\d{4}-\d{4,}|GHSA(-[23456789cfghjmpqrvwx]{4}){3})$/;
const FULL_SEVERITY = "UNKNOWN,LOW,MEDIUM,HIGH,CRITICAL";
const declLines = [];
const accepted = new Map(); // "<id> <purl>" -> exception id
const declared = new Map(); // every declared pair -> exception id (duplicates fail)
for (const e of entries) {
  if (e.trivyIgnore === undefined) continue;
  const id = e.id ?? "?";
  if (!Array.isArray(e.trivyIgnore)) errors.push(`${id}: trivyIgnore must be a list of {id, purl}`);
  const decls = Array.isArray(e.trivyIgnore) ? e.trivyIgnore : [];
  if (Array.isArray(e.trivyIgnore) && decls.length === 0) errors.push(`${id}: empty trivyIgnore`);
  const temporary = Boolean(e.expires) && realDate(e.expires);
  if (!temporary)
    errors.push(`${id}: trivyIgnore is allowed only for a temporary exception with an expiry date`);
  const valid =
    temporary &&
    approvedRows.has(id) &&
    expiryMatches.has(id) &&
    !duplicateIds.has(id) &&
    days(today, e.expires) >= 0;
  for (const d of decls) {
    if (!d || typeof d.id !== "string" || !VULN_ID.test(d.id) || typeof d.purl !== "string") {
      errors.push(
        `${id}: trivyIgnore entries need a CVE/GHSA 'id' and a 'purl': ${JSON.stringify(d)}`,
      );
      continue;
    }
    if (!EXACT_PURL.test(d.purl)) {
      errors.push(`${id}: trivyIgnore purl '${d.purl}' is not an exact versioned package URL`);
      continue;
    }
    const key = `${d.id} ${d.purl}`;
    if (declared.has(key))
      errors.push(`${id}: trivyIgnore pair ${key} is already declared by ${declared.get(key)}`);
    declared.set(key, id);
    if (valid) accepted.set(key, id);
    declLines.push(
      `${id}: ${d.id} ${d.purl} ${valid ? `accepted through ${e.expires}` : "NOT accepted (not approved in §5 with the same expiry, duplicate id, or expired)"}`,
    );
  }
}

// Defence in depth against accidental or common misuse (deliberate edits of the CI scripts are caught by the
// gate-configuration file review; the owner merges). Collected separately so the Trivy gate step fails on them too.
const guardErrors = [];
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
const lockFiles = []; // packages.lock.json files Trivy must have scanned
function walk(dir, rel) {
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const relPath = rel ? `${rel}/${entry.name}` : entry.name;
    if (entry.isDirectory()) {
      if (!SKIP_DIRS.has(entry.name) && relPath !== ".claude/worktrees")
        walk(path.join(dir, entry.name), relPath);
    } else if (/^\.trivyignore/i.test(entry.name)) {
      guardErrors.push(
        `${relPath}: Trivy ignore files are not allowed (accepted findings: docs/exceptions.json)`,
      );
    } else if (/\.rego$/i.test(entry.name)) {
      guardErrors.push(`${relPath}: Rego policy files (Trivy ignore policies) are not allowed`);
    } else if (entry.name === "packages.lock.json") {
      lockFiles.push(relPath);
    }
  }
}
walk(root, "");

// trivy.yaml: allow-list layout — only the `license:` categories with plain list items (block style; the only
// flow syntax accepted is an empty list `[]`). Anything else (severity, scan.skip-*, vulnerability.*, ...) fails.
const trivyConfig = path.join(root, "trivy.yaml");
if (fs.existsSync(trivyConfig)) {
  const text = fs.readFileSync(trivyConfig, "utf8");
  if (CONTROL.test(text))
    guardErrors.push("trivy.yaml: contains control or line-separator characters");
  text.split("\n").forEach((rawLine, i) => {
    const line = rawLine.replace(/\r$/, "");
    if (/^\s*(#.*)?$/.test(line)) return;
    if (
      line === "license:" ||
      /^ {2}(forbidden|restricted|reciprocal|notice|permissive|unencumbered):( \[\])?$/.test(
        line,
      ) ||
      /^ {4}- [A-Za-z0-9.+-]+$/.test(line)
    )
      return;
    guardErrors.push(
      `trivy.yaml:${i + 1}: not allowed by the licence-policy allow-list ('${line.trim()}')`,
    );
  });
}

// CI scripts and workflows: ignore files stay disabled (`--ignorefile=` only), no other ignore/filter flags,
// fixed skip-dirs, full severity list on the vulnerability scan, no TRIVY_* settings other than the scripts' own.
const ALLOWED_TRIVY_NAMES = new Set([
  "TRIVY_IMAGE",
  "TRIVY_CACHE_VOLUME",
  "TRIVY_CACHE_DIR",
  "TRIVY_FS",
]);
const TRIVY_CONFIG = "/src/trivy.yaml";
// Trivy's short options -c (--config) and -s (--severity) (security follow-up L-A): the checks below read only the
// long forms, so the short ones are rejected. A single-dash option counts when its leading lower-case letters include
// c or s: `-c`, `-s`, `-sHIGH`, `-s=HIGH` and clusters such as `-qs` (Trivy's flag parser reads `-qs` as `-q -s`).
// They are rejected on every Trivy command — a logical line (joined over `\` / backtick continuations; comment lines
// are neither checked nor joined) that runs Trivy, or the body of an option array whose name contains "trivy" — and,
// quoted (the form used to build argument arrays), anywhere in the file. Other commands keep their own short options
// (`sh -c`, `dotnet build -c Release`, `[ -s file ]`, `uname -s`).
const TRIVY_COMMAND =
  /(?:^|[\s;&|({])(?:trivy|trivy_convert|Invoke-Trivy\w*)(?=\s|$)|\$\{?TRIVY_IMAGE\b|\$TrivyImage\b|\$\{TRIVY_FS\[@\]\}|@TrivyFs\b|aquasec\/trivy\b/i;
const SHORT_OPTION = /(?<=^|[\s'"(,])-([a-z]+)[^\s'",;)]*/g;
const QUOTED_SHORT_OPTION = /(?<=^|[\s(,=])['"](-([a-z]+)[^\s'"]*)['"]/g;
const TRIVY_ARRAY = /^[ \t]*(?:\w*trivy\w*=\(|\$\w*trivy\w*[ \t]*=[ \t]*@\()([^)]*)\)/gim;
const shortCs = (letters) => /[cs]/.test(letters);
function logicalLines(text) {
  const out = [];
  let pending = "";
  for (const raw of text.split("\n")) {
    const line = raw.replace(/\r$/, "");
    if (!pending && /^\s*#/.test(line)) {
      out.push(line);
      continue;
    }
    if (/[\\`]$/.test(line)) {
      pending += `${line.slice(0, -1)} `;
      continue;
    }
    out.push(pending + line);
    pending = "";
  }
  if (pending) out.push(pending);
  return out;
}
const ALLOWED_SKIP_DIRS = new Set(["**/bin", "**/obj", "artifacts", ".claude/worktrees"]);
const workflowDir = path.join(root, ".github/workflows");
const ciFiles = [
  "scripts/ci.sh",
  "scripts/ci.ps1",
  "scripts/container-scan.mjs",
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
  const lineOf = (index) =>
    text.slice(text.lastIndexOf("\n", index) + 1, text.indexOf("\n", index) >>> 0);
  // Ignore/filter options, and options that change which packages, severities or vulnerability DB the scan uses.
  const flags = text.match(
    /--(?:(?:ignore-unfixed|ignore-status|ignore-policy|vex|skip-files|env-file|show-suppressed|pkg-types|pkg-relationships|vuln-severity-source|db-repository|java-db-repository|skip-db-update|skip-java-db-update|offline-scan)\b|include-dev-deps=)/g,
  );
  if (flags)
    guardErrors.push(`${rel}: forbidden Trivy option(s): ${[...new Set(flags)].join(", ")}`);
  const names = [...text.matchAll(/\bTRIVY_[A-Z0-9_]+/g)].map((m) => m[0]);
  const unknown = [...new Set(names)].filter((n) => !ALLOWED_TRIVY_NAMES.has(n));
  if (unknown.length) guardErrors.push(`${rel}: Trivy settings not allowed: ${unknown.join(", ")}`);
  for (const m of text.matchAll(/--ignorefile\S*/g)) {
    const after = text.slice(m.index + m[0].length);
    const quote = m[0].match(/^--ignorefile=(['"])/)?.[1];
    if (
      // Empty, or empty and quoted as one element of an argument list ('--ignorefile=',).
      !/^--ignorefile=(?:['"]?\)?|['"],)$/.test(m[0]) ||
      (quote && text[m.index - 1] !== quote) ||
      /^\s*\+/.test(after)
    )
      guardErrors.push(
        `${rel}: '${m[0]}' — only an empty --ignorefile= (ignore files disabled) is allowed`,
      );
  }
  for (const m of text.matchAll(/--skip-dirs['"]?(?:,\s*|\s+|=)['"]?([^\s'",)]+)/g))
    if (!ALLOWED_SKIP_DIRS.has(m[1]))
      guardErrors.push(`${rel}: --skip-dirs '${m[1]}' is not allowed`);
  for (const m of text.matchAll(/--severity['"]?(?:,\s*|\s+|=)['"]?([A-Z,]+)/g)) {
    const licence = /license/.test(lineOf(m.index));
    if (m[1] !== FULL_SEVERITY && !(licence && m[1] === "UNKNOWN,HIGH,CRITICAL"))
      guardErrors.push(
        `${rel}: --severity ${m[1]} is not allowed (vulnerability scan: ${FULL_SEVERITY})`,
      );
  }
  // --config: Trivy only with /src/trivy.yaml; the Semgrep scan line only with .semgrep/alias.yml. A value that
  // cannot be read on the same line (e.g. after a line continuation) fails too.
  for (const m of text.matchAll(/--config\b/g)) {
    const value = text
      .slice(m.index + m[0].length)
      .match(/^['"]?(?:,[ \t]*|[ \t]+|=)['"]?([^\s'",)]+)/)?.[1];
    const semgrep = /\bsemgrep scan\b/.test(lineOf(m.index));
    if (value !== TRIVY_CONFIG && !(semgrep && value === ".semgrep/alias.yml"))
      guardErrors.push(
        `${rel}: --config '${value ?? ""}' is not allowed (Trivy: --config ${TRIVY_CONFIG} only)`,
      );
  }
  // Short -c / -s (L-A): on Trivy commands and Trivy option arrays, and quoted anywhere.
  const shortFound = new Set();
  const trivyCommands = [
    ...logicalLines(text).filter((l) => !/^\s*#/.test(l) && TRIVY_COMMAND.test(l)),
    ...[...text.matchAll(TRIVY_ARRAY)].map((m) => m[1]),
  ];
  for (const command of trivyCommands)
    for (const m of command.matchAll(SHORT_OPTION)) if (shortCs(m[1])) shortFound.add(m[0]);
  for (const line of text.split("\n"))
    if (!/^\s*#/.test(line))
      for (const m of line.matchAll(QUOTED_SHORT_OPTION)) if (shortCs(m[2])) shortFound.add(m[1]);
  if (shortFound.size)
    guardErrors.push(
      `${rel}: short Trivy option(s) not allowed: ${[...shortFound].join(", ")} (Trivy -c/-s; use the checked long forms --config / --severity)`,
    );
  // The scan of the shipped image has no lock files and no trivy.yaml, but it must look for both kinds of finding:
  // a report without the secret scan would look the same as a clean one.
  if (rel === "scripts/container-scan.mjs") {
    if (!text.includes('"--scanners", "vuln,secret"'))
      guardErrors.push(`${rel}: the image scan must pass --scanners vuln,secret`);
    if (!text.includes(`"--severity", "${FULL_SEVERITY}"`))
      guardErrors.push(`${rel}: the image scan must pass --severity ${FULL_SEVERITY}`);
  }
  if (rel === "scripts/ci.sh" || rel === "scripts/ci.ps1") {
    // The vulnerability scan command = its line, with the common option array (ci.sh "${TRIVY_FS[@]}",
    // ci.ps1 @TrivyFs) expanded from its single definition.
    const arrayDefs = [...text.matchAll(/^(?:TRIVY_FS=\(|\$TrivyFs = @\()([^)]*)\)/gm)];
    if (arrayDefs.length > 1)
      guardErrors.push(`${rel}: the Trivy option array is defined more than once`);
    const commonOptions = arrayDefs.length === 1 ? arrayDefs[0][1] : "";
    const vulnScans = [...text.matchAll(/--scanners['"]?(?:,\s*|\s+)['"]?vuln\b/g)];
    if (vulnScans.length === 0) guardErrors.push(`${rel}: no Trivy vulnerability scan found`);
    for (const m of vulnScans) {
      const line = lineOf(m.index);
      const command = /"\$\{TRIVY_FS\[@\]\}"|@TrivyFs\b/.test(line)
        ? `${line} ${commonOptions}`
        : line;
      if (!/--severity['"]?(?:,\s*|\s+)['"]?UNKNOWN,LOW,MEDIUM,HIGH,CRITICAL\b/.test(line))
        guardErrors.push(`${rel}: the vulnerability scan must pass --severity ${FULL_SEVERITY}`);
      if (!/--include-dev-deps(?![\w=-])/.test(command))
        guardErrors.push(`${rel}: the vulnerability scan must pass --include-dev-deps`);
      if (!/--config['"]?(?:,\s*|\s+)['"]?\/src\/trivy\.yaml(?![\w.-])/.test(command))
        guardErrors.push(`${rel}: the vulnerability scan must pass --config ${TRIVY_CONFIG}`);
    }
  }
}

// `--trivy-gate <report.json>`: evaluate the unfiltered Trivy JSON report (no warnings file, no job summary).
if (gateReport !== undefined) {
  // Register errors (docs/exceptions.json and REVIEW-GATES §5) fail this step too.
  const gateErrors = [...errors.map((e) => `exception register: ${e}`), ...guardErrors];
  let reportText;
  try {
    reportText = fs.readFileSync(path.resolve(gateReport), "utf8");
  } catch (error) {
    console.log(`FAIL: cannot read the Trivy report ${gateReport}: ${error.message}`);
    process.exit(1);
  }
  let report;
  try {
    report = JSON.parse(reportText);
  } catch (error) {
    console.log(`FAIL: the Trivy report ${gateReport} is not valid JSON: ${error.message}`);
    process.exit(1);
  }
  const isObject = (x) => x !== null && typeof x === "object" && !Array.isArray(x);
  if (!isObject(report) || report.SchemaVersion !== 2 || !Array.isArray(report.Results))
    gateErrors.push("the report is not a Trivy JSON report (SchemaVersion 2 with Results)");
  const results = (isObject(report) && Array.isArray(report.Results) ? report.Results : []).filter(
    (r) => {
      if (isObject(r)) return true;
      gateErrors.push("the report has a Result that is not an object");
      return false;
    },
  );
  // The report must cover every lock file of the repository (nothing skipped or filtered out of the scan).
  const byTarget = new Map(results.map((r) => [r.Target, r]));
  const expected = [
    ...(fs.existsSync(path.join(root, "pnpm-lock.yaml")) ? [["pnpm-lock.yaml", "pnpm"]] : []),
    // Lock files with no NuGet package (empty, or project references only) produce no Trivy result; unreadable
    // ones are expected.
    ...lockFiles
      .filter((f) => {
        try {
          const deps = JSON.parse(fs.readFileSync(path.join(root, f), "utf8")).dependencies ?? {};
          return Object.values(deps).some((tfm) =>
            Object.values(tfm ?? {}).some((p) => p?.type !== "Project"),
          );
        } catch {
          return true;
        }
      })
      .sort()
      .map((f) => [f, "nuget"]),
  ];
  for (const [target, type] of expected) {
    const r = byTarget.get(target);
    if (!r || r.Type !== type) gateErrors.push(`the report has no ${type} result for ${target}`);
    else if (!Array.isArray(r.Packages) || r.Packages.length === 0)
      gateErrors.push(`the report lists no packages for ${target} (expected --list-all-pkgs)`);
  }
  for (const r of results)
    if (Array.isArray(r.ModifiedFindings) && r.ModifiedFindings.length)
      gateErrors.push(
        `${r.Target}: the report contains suppressed findings (ignore mechanism in use)`,
      );

  // Every finding is checked: Vulnerabilities must be a list (when present) and every severity a known Trivy
  // severity (compared in upper case), so a malformed report cannot hide a HIGH/CRITICAL finding.
  const SEVERITIES = new Set(["UNKNOWN", "LOW", "MEDIUM", "HIGH", "CRITICAL"]);
  const rows = [];
  for (const r of results) {
    if (!("Vulnerabilities" in r)) continue;
    if (!Array.isArray(r.Vulnerabilities)) {
      gateErrors.push(`${r.Target}: Vulnerabilities is not an array in the report`);
      continue;
    }
    for (const v of r.Vulnerabilities) {
      if (!isObject(v)) {
        gateErrors.push(`${r.Target}: a vulnerability entry is not an object`);
        continue;
      }
      const severity = typeof v.Severity === "string" ? v.Severity.toUpperCase() : "";
      const purl = typeof v.PkgIdentifier?.PURL === "string" ? v.PkgIdentifier.PURL : "";
      if (!SEVERITIES.has(severity)) {
        gateErrors.push(
          `${v.VulnerabilityID} ${purl || v.PkgName} in ${r.Target}: unknown severity ${JSON.stringify(v.Severity)}`,
        );
        continue;
      }
      if (severity !== "HIGH" && severity !== "CRITICAL") continue;
      const pair = `${v.VulnerabilityID} ${purl}`;
      let by = accepted.get(pair);
      let notDev = false;
      if (by) {
        // trivyIgnore accepts development dependencies only: the finding's package in the same Result (matched by
        // PkgID, PkgIdentifier.UID or PURL) must exist and every match must have "Dev": true.
        const matches = (Array.isArray(r.Packages) ? r.Packages : []).filter(
          (p) =>
            isObject(p) &&
            ((v.PkgID && p.ID === v.PkgID) ||
              (v.PkgIdentifier?.UID && p.Identifier?.UID === v.PkgIdentifier.UID) ||
              (purl && p.Identifier?.PURL === purl)),
        );
        if (matches.length === 0) {
          gateErrors.push(
            `accepted pair ${pair}: no matching package in ${r.Target} to confirm it is a development dependency`,
          );
          notDev = true;
        } else if (!matches.every((p) => p.Dev === true)) {
          gateErrors.push(
            `accepted pair ${pair} is now in a non-dev dependency (EX condition 1/7) in ${r.Target}`,
          );
          notDev = true;
        }
        if (notDev) by = undefined;
      }
      rows.push({ r, v, severity, purl, by, notDev });
    }
  }
  const fmt = (cells) =>
    cells.map((c, i) => String(c).padEnd([28, 14, 11, 18, 9, 14, 0][i])).join(" ");
  console.log(`today (UTC): ${today}; HIGH/CRITICAL findings: ${rows.length}`);
  if (rows.length) {
    console.log(
      fmt(["TARGET", "PACKAGE", "VERSION", "VULNERABILITY", "SEVERITY", "FIXED", "DECISION"]),
    );
    for (const { r, v, severity, by, notDev } of rows)
      console.log(
        fmt([
          r.Target,
          v.PkgName,
          v.InstalledVersion,
          v.VulnerabilityID,
          severity,
          v.FixedVersion ?? "-",
          by ? `accepted (${by})` : notDev ? "FAIL (not a dev dependency)" : "FAIL",
        ]),
      );
  }
  const acceptedRows = rows.filter((x) => x.by);
  const blocking = rows.filter((x) => !x.by);
  if (acceptedRows.length) {
    console.log(
      "Accepted by approved, unexpired exceptions (docs/exceptions.json trivyIgnore, REVIEW-GATES §5):",
    );
    for (const { v, severity, purl, by } of acceptedRows)
      console.log(`  ${by}: ${v.VulnerabilityID} ${purl} (${severity})`);
  }
  for (const { v, severity, purl, notDev } of blocking)
    if (!notDev)
      gateErrors.push(
        `${v.VulnerabilityID} ${purl || v.PkgName} (${severity}) is not covered by an approved, unexpired exception`,
      );
  for (const e of gateErrors) console.log(`FAIL: ${e}`);
  console.log(
    gateErrors.length === 0
      ? `PASS: no HIGH/CRITICAL finding outside approved exceptions (${acceptedRows.length} accepted)`
      : `FAIL: ${blocking.length} blocking HIGH/CRITICAL finding(s), ${gateErrors.length - blocking.length} other error(s)`,
  );
  process.exit(gateErrors.length === 0 ? 0 : 1);
}
errors.push(...guardErrors);

console.log(
  `today (UTC): ${today}; ${entries.length} exception(s); warning window ${WARN_DAYS} days`,
);
for (const line of lines) console.log(`  ${line}`);
for (const line of declLines) console.log(`  trivyIgnore ${line}`);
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
    ...declLines.map((l) => `- trivyIgnore \`${l}\``),
    ...warnings.map((w) => `- **WARN:** ${w}`),
    ...errors.map((e) => `- **FAIL:** ${e}`),
    "",
  ];
  fs.appendFileSync(process.env.GITHUB_STEP_SUMMARY, summary.join("\n"));
}
process.exit(errors.length === 0 ? 0 : 1);
