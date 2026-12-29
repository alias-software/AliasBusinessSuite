// Self-test for scripts/check-exceptions.mjs (exception gate, Trivy ignore-mechanism guard, `--trivy-gate` evaluator).
// Plain node, no dependency. Each case builds a throw-away repository fixture in the OS temp directory (copies of the
// real check-exceptions.mjs, ci.sh, ci.ps1, workflows and trivy.yaml plus synthetic exceptions, §5 table, lock files
// and Trivy report), runs the script there and checks the exit code and output. "Today" is computed ONCE (UTC) and
// passed to every child run through ALIAS_EXCEPTIONS_TODAY, so the expiry cases cannot flip at midnight; the child
// runs without CI / GITHUB_ACTIONS because the script refuses that override in CI (the real gate never gets it).
// Run: node scripts/check-exceptions.test.mjs
import { spawnSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";

const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const TODAY = new Date().toISOString().slice(0, 10);
const dayOffset = (n) =>
  new Date(Date.parse(`${TODAY}T00:00:00Z`) + n * 86400000).toISOString().slice(0, 10);
const PURL = "pkg:npm/demo@1.0.0";

function vuln(id, severity, purl = PURL) {
  const name = purl.replace(/^pkg:npm\//, "").split("@")[0];
  const version = purl.split("@").pop().split("?")[0];
  return {
    VulnerabilityID: id,
    PkgID: `${name}@${version}`,
    PkgName: name,
    InstalledVersion: version,
    PkgIdentifier: { PURL: purl, UID: `uid-${name}-${version}` },
    Severity: severity,
    FixedVersion: "9.9.9",
  };
}

// Edit docs/exceptions.json as an object.
const json = (fn) => (text) => {
  const data = JSON.parse(text);
  fn(data);
  return JSON.stringify(data, null, 2);
};

function baseFixture() {
  return {
    expires: dayOffset(30),
    section5: true,
    trivyIgnore: [{ id: "CVE-2099-0001", purl: PURL }],
    exceptionsExtra: "",
    vulns: [vuln("CVE-2099-0001", "CRITICAL"), vuln("CVE-2099-0100", "MEDIUM")],
    nugetResult: true,
    dev: true, // Dev flag of the pnpm package demo@1.0.0 in the report
    files: {}, // extra or replaced files: relative path -> content (null = delete)
    edit: {}, // relative path -> (text) => text
  };
}

function build(f) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "alias-exc-test-"));
  const write = (rel, text) => {
    fs.mkdirSync(path.dirname(path.join(dir, rel)), { recursive: true });
    fs.writeFileSync(path.join(dir, rel), text);
  };
  const copy = (rel) => write(rel, fs.readFileSync(path.join(repo, rel), "utf8"));
  copy("scripts/check-exceptions.mjs");
  copy("scripts/ci.sh");
  copy("scripts/ci.ps1");
  copy("scripts/container-scan.mjs");
  copy("trivy.yaml");
  for (const w of fs.readdirSync(path.join(repo, ".github/workflows")))
    copy(`.github/workflows/${w}`);
  const exceptions = {
    exceptions: [
      {
        id: "EX-99",
        title: `fixture exception${f.exceptionsExtra}`,
        approved: "2026-01-01",
        approver: "self-test",
        expires: f.expires,
        trivyIgnore: f.trivyIgnore,
      },
    ],
  };
  write("docs/exceptions.json", JSON.stringify(exceptions, null, 2));
  const row = f.section5
    ? `| EX-99 (approved 2026-01-01, self-test) | g | s | r | a | ${f.section5Expiry ?? f.expires} |\n`
    : "";
  write(
    "docs/REVIEW-GATES.md",
    `# Gates\n\n## 5. Approved exceptions\n\n| Id | Gate | Scope | Reason | Approver | Expiry |\n|---|---|---|---|---|---|\n${row}\n## 6. Next\n`,
  );
  write("pnpm-lock.yaml", "lockfileVersion: '9.0'\n");
  write(
    "src/App/packages.lock.json",
    JSON.stringify({ version: 2, dependencies: { "net10.0": { Lib: { type: "Direct" } } } }),
  );
  write(
    "src/Empty/packages.lock.json",
    JSON.stringify({
      version: 2,
      dependencies: { "net10.0": { "app.core": { type: "Project" } } },
    }),
  );
  const results = [
    {
      Target: "pnpm-lock.yaml",
      Class: "lang-pkgs",
      Type: "pnpm",
      Packages: [
        {
          ID: "demo@1.0.0",
          Name: "demo",
          Identifier: { PURL: f.packagePurl ?? PURL, UID: "uid-demo-1.0.0" },
          Version: "1.0.0",
          Dev: f.dev,
        },
      ],
      Vulnerabilities: f.vulns,
    },
  ];
  if (f.nugetResult)
    results.push({
      Target: "src/App/packages.lock.json",
      Class: "lang-pkgs",
      Type: "nuget",
      Packages: [{ Name: "Lib", Version: "1.0.0" }],
    });
  write("artifacts/report.json", JSON.stringify({ SchemaVersion: 2, Results: results }));
  for (const [rel, text] of Object.entries(f.files)) {
    if (text === null) fs.rmSync(path.join(dir, rel), { force: true });
    else write(rel, text);
  }
  for (const [rel, fn] of Object.entries(f.edit))
    write(rel, fn(fs.readFileSync(path.join(dir, rel), "utf8")));
  return dir;
}

// mode: "gate" (--trivy-gate <report>), "main" (no argument), or an explicit argument list (relative to the fixture).
function run(dir, mode, extraEnv = {}) {
  const env = { ...process.env, ALIAS_EXCEPTIONS_TODAY: TODAY };
  delete env.CI;
  delete env.GITHUB_ACTIONS;
  delete env.GITHUB_STEP_SUMMARY;
  Object.assign(env, extraEnv);
  const args = [path.join(dir, "scripts/check-exceptions.mjs")];
  if (mode === "gate") args.push("--trivy-gate", path.join(dir, "artifacts/report.json"));
  else if (Array.isArray(mode)) args.push(...mode);
  const r = spawnSync(process.execPath, args, { cwd: dir, env, encoding: "utf8" });
  return { code: r.status, out: `${r.stdout}${r.stderr}` };
}

// [name, fixture changes, mode ("gate" | "main" | argument list), expected exit code, text(s) the output must contain]
const cases = [
  ["declared pair accepted (gate)", {}, "gate", 0, "accepted (EX-99)"],
  ["baseline exception gate", {}, "main", 0, "trivyIgnore EX-99"],
  [
    "other CVE on the same purl fails",
    { vulns: [vuln("CVE-2099-0001", "CRITICAL"), vuln("CVE-2099-0002", "HIGH")] },
    "gate",
    1,
    "CVE-2099-0002 pkg:npm/demo@1.0.0 (HIGH) is not covered",
  ],
  [
    "same CVE on another version fails",
    { vulns: [vuln("CVE-2099-0001", "CRITICAL", "pkg:npm/demo@1.0.1")] },
    "gate",
    1,
    "CVE-2099-0001 pkg:npm/demo@1.0.1 (CRITICAL) is not covered",
  ],
  ["expired exception fails (gate)", { expires: dayOffset(-1) }, "gate", 1, "is not covered"],
  ["expired exception fails (main)", { expires: dayOffset(-1) }, "main", 1, "expired on"],
  [
    "exception valid through its expiry day",
    { expires: dayOffset(0) },
    "gate",
    0,
    "accepted (EX-99)",
  ],
  ["exception without a §5 row fails", { section5: false }, "gate", 1, "is not covered"],
  [
    "extra CRITICAL on another package fails",
    {
      vulns: [
        vuln("CVE-2099-0001", "CRITICAL"),
        vuln("CVE-2099-0003", "CRITICAL", "pkg:npm/other@2.0.0"),
      ],
    },
    "gate",
    1,
    "CVE-2099-0003 pkg:npm/other@2.0.0 (CRITICAL) is not covered",
  ],
  [
    "missing lock-file target fails",
    { nugetResult: false },
    "gate",
    1,
    "no nuget result for src/App/packages.lock.json",
  ],
  [
    "suppressed findings in the report fail",
    {
      edit: {
        "artifacts/report.json": (t) =>
          t.replace('"Type":"pnpm",', '"Type":"pnpm","ModifiedFindings":[{}],'),
      },
    },
    "gate",
    1,
    "suppressed findings",
  ],
  [
    ".trivyignore present fails",
    { files: { ".trivyignore": "CVE-2099-0002\n" } },
    "main",
    1,
    ".trivyignore: Trivy ignore files",
  ],
  [
    ".trivyignore.yaml fails the gate too",
    { files: { "web/.trivyignore.yaml": "vulnerabilities: []\n" } },
    "gate",
    1,
    "Trivy ignore files",
  ],
  [
    "Rego policy fails",
    { files: { "policy/ignore.rego": "package trivy\n" } },
    "main",
    1,
    "Rego policy",
  ],
  [
    "trivy.yaml flow syntax fails",
    { edit: { "trivy.yaml": (t) => t.replace("  permissive: []", "  permissive: [MIT]") } },
    "main",
    1,
    "trivy.yaml:",
  ],
  [
    "trivy.yaml severity key fails",
    { edit: { "trivy.yaml": (t) => `${t}severity: CRITICAL\n` } },
    "main",
    1,
    "severity: CRITICAL",
  ],
  [
    "trivy.yaml scan.skip-files fails",
    { edit: { "trivy.yaml": (t) => `${t}scan:\n  skip-files:\n    - pnpm-lock.yaml\n` } },
    "main",
    1,
    "skip-files",
  ],
  [
    "exceptions.json with U+0085 fails",
    { exceptionsExtra: "\u0085" },
    "main",
    1,
    "control or line-separator",
  ],
  [
    "quoted --ignorefile value in ci.sh fails",
    {
      edit: {
        "scripts/ci.sh": (t) =>
          t.replace("convert --quiet --ignorefile= ", 'convert --quiet --ignorefile="$F" '),
      },
    },
    "main",
    1,
    "only an empty --ignorefile=",
  ],
  [
    "concatenated --ignorefile in ci.ps1 fails",
    {
      edit: {
        "scripts/ci.ps1": (t) => t.replace("'--ignorefile=' @args", "('--ignorefile=' + $f) @args"),
      },
    },
    "main",
    1,
    "only an empty --ignorefile=",
  ],
  [
    "vulnerability scan without the full severity list fails",
    {
      edit: {
        "scripts/ci.sh": (t) =>
          t.replace(
            "--scanners vuln --severity UNKNOWN,LOW,MEDIUM,HIGH,CRITICAL",
            "--scanners vuln --severity HIGH,CRITICAL",
          ),
      },
    },
    "main",
    1,
    "--severity HIGH,CRITICAL is not allowed",
  ],
  [
    "other skip-dirs fails",
    {
      edit: {
        "scripts/ci.sh": (t) =>
          t.replace("--skip-dirs artifacts", "--skip-dirs artifacts --skip-dirs web"),
      },
    },
    "main",
    1,
    "--skip-dirs 'web'",
  ],
  [
    "ignore flag in ci.ps1 fails",
    {
      edit: { "scripts/ci.ps1": (t) => t.replace("'--quiet',", "'--quiet', '--ignore-unfixed',") },
    },
    "main",
    1,
    "--ignore-unfixed",
  ],
  [
    "ignore flag in container-scan.mjs fails",
    {
      edit: {
        "scripts/container-scan.mjs": (t) =>
          t.replace('"--quiet",', '"--quiet", "--ignore-unfixed",'),
      },
    },
    "main",
    1,
    "scripts/container-scan.mjs: forbidden Trivy option(s): --ignore-unfixed",
  ],
  [
    "container-scan.mjs without the secret scan fails",
    {
      edit: {
        "scripts/container-scan.mjs": (t) => t.replace('"vuln,secret"', '"vuln"'),
      },
    },
    "main",
    1,
    "the image scan must pass --scanners vuln,secret",
  ],
  [
    "ignore file in container-scan.mjs fails",
    {
      edit: {
        "scripts/container-scan.mjs": (t) => t.replace('"--ignorefile="', '"--ignorefile=/scan/x"'),
      },
    },
    "main",
    1,
    "only an empty --ignorefile=",
  ],
  [
    "lower severity list in container-scan.mjs fails",
    {
      edit: {
        "scripts/container-scan.mjs": (t) =>
          t.replace('"UNKNOWN,LOW,MEDIUM,HIGH,CRITICAL"', '"CRITICAL"'),
      },
    },
    "main",
    1,
    "--severity CRITICAL is not allowed",
  ],
  [
    "TRIVY_* setting in a workflow fails",
    {
      edit: {
        ".github/workflows/ci.yml": (t) =>
          t.replace("TRIVY_CACHE_DIR:", "TRIVY_SEVERITY: CRITICAL\n          TRIVY_CACHE_DIR:"),
      },
    },
    "main",
    1,
    "TRIVY_SEVERITY",
  ],
  [
    "--env-file in ci.sh fails",
    {
      edit: {
        "scripts/ci.sh": (t) =>
          t.replace(
            'docker run --rm --network none -v "$ARTIFACTS_MOUNT',
            'docker run --rm --env-file x.env --network none -v "$ARTIFACTS_MOUNT',
          ),
      },
    },
    "main",
    1,
    "--env-file",
  ],
  [
    // The finding carries the same qualified purl, so it would be accepted without the exact-purl check.
    "non-exact trivyIgnore purl is rejected",
    {
      trivyIgnore: [{ id: "CVE-2099-0001", purl: "pkg:npm/demo@1.0.0?arch=x" }],
      vulns: [vuln("CVE-2099-0001", "CRITICAL", "pkg:npm/demo@1.0.0?arch=x")],
      packagePurl: "pkg:npm/demo@1.0.0?arch=x",
    },
    "main",
    1,
    "is not an exact versioned package URL",
  ],
  [
    "--trivy-gate without a path fails",
    {},
    ["--trivy-gate"],
    1,
    "--trivy-gate needs a report path",
  ],
  [
    "--trivy-gate=<path> form fails",
    {},
    ["--trivy-gate=artifacts/report.json"],
    1,
    "'--trivy-gate=<path>' is not supported",
  ],
  ["unknown argument fails", {}, ["--gate"], 1, "unknown argument '--gate'"],
  [
    "extra argument after the report fails",
    {},
    ["--trivy-gate", "artifacts/report.json", "--verbose"],
    1,
    "unknown argument '--verbose'",
  ],
  // Exception register errors fail the Trivy gate on their own (it does not rely on the "exception expiry" gate).
  [
    "missing docs/exceptions.json fails",
    { files: { "docs/exceptions.json": null } },
    "gate",
    1,
    "cannot read docs/exceptions.json",
  ],
  [
    "unparseable docs/exceptions.json fails",
    { files: { "docs/exceptions.json": "{ not json" } },
    "gate",
    1,
    "cannot read docs/exceptions.json",
  ],
  [
    "duplicate exception id fails (gate)",
    { edit: { "docs/exceptions.json": json((d) => d.exceptions.push({ ...d.exceptions[0] })) } },
    "gate",
    1,
    [
      "duplicate exception id 'EX-99'",
      "CVE-2099-0001 pkg:npm/demo@1.0.0 (CRITICAL) is not covered",
    ],
  ],
  [
    "duplicate exception id fails (main)",
    { edit: { "docs/exceptions.json": json((d) => d.exceptions.push({ ...d.exceptions[0] })) } },
    "main",
    1,
    "duplicate exception id 'EX-99'",
  ],
  [
    "§5 expiry different from the JSON expiry fails the gate",
    { section5Expiry: dayOffset(40) },
    "gate",
    1,
    ["must state exactly", "CVE-2099-0001 pkg:npm/demo@1.0.0 (CRITICAL) is not covered"],
  ],
  [
    "§5 expiry with a second date fails the gate",
    { section5Expiry: `${dayOffset(30)} — extended to ${dayOffset(60)}` },
    "gate",
    1,
    ["must state exactly", "is not covered"],
  ],
  [
    "malformed trivyIgnore id fails",
    { trivyIgnore: [{ id: "CVE-1", purl: PURL }] },
    "gate",
    1,
    "trivyIgnore entries need a CVE/GHSA 'id' and a 'purl'",
  ],
  [
    "non-string trivyIgnore id fails",
    { trivyIgnore: [{ id: 42, purl: PURL }] },
    "gate",
    1,
    "trivyIgnore entries need a CVE/GHSA 'id' and a 'purl'",
  ],
  [
    "trivyIgnore on an exception without expiry fails",
    { expires: null, section5Expiry: "none" },
    "gate",
    1,
    ["trivyIgnore is allowed only for a temporary exception", "is not covered"],
  ],
  ["empty trivyIgnore fails", { trivyIgnore: [] }, "gate", 1, "EX-99: empty trivyIgnore"],
  [
    "trivyIgnore that is not a list fails",
    { trivyIgnore: { id: "CVE-2099-0001", purl: PURL } },
    "gate",
    1,
    "trivyIgnore must be a list",
  ],
  [
    "pair declared twice fails",
    {
      trivyIgnore: [
        { id: "CVE-2099-0001", purl: PURL },
        { id: "CVE-2099-0001", purl: PURL },
      ],
    },
    "gate",
    1,
    "is already declared by EX-99",
  ],
  ["date override refused in CI", { env: { CI: "true" } }, "gate", 1, "refused in CI"],
  // Development dependencies only (EX condition 1/7).
  [
    "accepted pair on a non-dev package fails",
    { dev: false },
    "gate",
    1,
    [
      "accepted pair CVE-2099-0001 pkg:npm/demo@1.0.0 is now in a non-dev dependency",
      "FAIL (not a dev dependency)",
    ],
  ],
  [
    "accepted pair on a package without Dev flag fails",
    { dev: undefined },
    "gate",
    1,
    "is now in a non-dev dependency",
  ],
  [
    "accepted pair without a matching package fails",
    {
      edit: {
        "artifacts/report.json": (t) =>
          t
            .replace('"ID":"demo@1.0.0"', '"ID":"other@1.0.0"')
            .replace('"UID":"uid-demo-1.0.0"', '"UID":"uid-other"')
            .replace(
              '"PURL":"pkg:npm/demo@1.0.0","UID":"uid-other"',
              '"PURL":"pkg:npm/other@1.0.0","UID":"uid-other"',
            ),
      },
    },
    "gate",
    1,
    "no matching package in pnpm-lock.yaml to confirm it is a development dependency",
  ],
  // Malformed reports.
  [
    "missing report file fails",
    { files: { "artifacts/report.json": null } },
    "gate",
    1,
    "FAIL: cannot read the Trivy report",
  ],
  [
    "non-JSON report fails",
    { files: { "artifacts/report.json": "not json" } },
    "gate",
    1,
    "is not valid JSON",
  ],
  [
    "report without SchemaVersion 2 fails",
    {
      edit: { "artifacts/report.json": (t) => t.replace('"SchemaVersion":2', '"SchemaVersion":1') },
    },
    "gate",
    1,
    "the report is not a Trivy JSON report (SchemaVersion 2 with Results)",
  ],
  [
    "report without Results fails",
    { files: { "artifacts/report.json": '{"SchemaVersion":2}' } },
    "gate",
    1,
    "the report is not a Trivy JSON report (SchemaVersion 2 with Results)",
  ],
  [
    "JSON null report fails",
    { files: { "artifacts/report.json": "null" } },
    "gate",
    1,
    "the report is not a Trivy JSON report",
  ],
  [
    "Vulnerabilities that is not an array fails",
    {
      edit: {
        "artifacts/report.json": (t) =>
          t.replace(
            /"Vulnerabilities":\[.*?\]\}/,
            '"Vulnerabilities":{"0":{"Severity":"CRITICAL"}}}',
          ),
      },
    },
    "gate",
    1,
    "pnpm-lock.yaml: Vulnerabilities is not an array",
  ],
  [
    "lower-case severity is still evaluated",
    { vulns: [vuln("CVE-2099-0001", "CRITICAL"), vuln("CVE-2099-0004", "high")] },
    "gate",
    1,
    "CVE-2099-0004 pkg:npm/demo@1.0.0 (HIGH) is not covered",
  ],
  [
    "unknown severity fails",
    { vulns: [vuln("CVE-2099-0001", "CRITICAL"), vuln("CVE-2099-0005", "SEVERE")] },
    "gate",
    1,
    'CVE-2099-0005 pkg:npm/demo@1.0.0 in pnpm-lock.yaml: unknown severity "SEVERE"',
  ],
  // Scan-command guard: dev dependencies included, fixed config, no package/severity/DB source options.
  [
    "vulnerability scan without --include-dev-deps fails (ci.sh)",
    {
      edit: {
        "scripts/ci.sh": (t) => t.replace("  --include-dev-deps --skip-dirs", "  --skip-dirs"),
      },
    },
    "gate",
    1,
    "scripts/ci.sh: the vulnerability scan must pass --include-dev-deps",
  ],
  [
    "vulnerability scan without --include-dev-deps fails (ci.ps1)",
    { edit: { "scripts/ci.ps1": (t) => t.replace("'--include-dev-deps', ", "") } },
    "main",
    1,
    "scripts/ci.ps1: the vulnerability scan must pass --include-dev-deps",
  ],
  [
    "--include-dev-deps=false fails",
    {
      edit: {
        "scripts/ci.sh": (t) =>
          t.replace(
            "--scanners vuln --severity",
            "--include-dev-deps=false --scanners vuln --severity",
          ),
      },
    },
    "main",
    1,
    "forbidden Trivy option(s): --include-dev-deps=",
  ],
  [
    "vulnerability scan without --config fails (ci.ps1)",
    { edit: { "scripts/ci.ps1": (t) => t.replace("'--config', '/src/trivy.yaml',", "") } },
    "gate",
    1,
    "scripts/ci.ps1: the vulnerability scan must pass --config /src/trivy.yaml",
  ],
  [
    "other --config path fails",
    {
      edit: {
        "scripts/ci.sh": (t) => t.replace("--config /src/trivy.yaml", "--config /src/other.yaml"),
      },
    },
    "main",
    1,
    ["--config '/src/other.yaml' is not allowed", "must pass --config /src/trivy.yaml"],
  ],
  [
    "second --config on the vulnerability scan fails",
    {
      edit: {
        "scripts/ci.sh": (t) =>
          t.replace(
            "--scanners vuln --severity",
            "--config=/src/x.yaml --scanners vuln --severity",
          ),
      },
    },
    "main",
    1,
    "--config '/src/x.yaml' is not allowed",
  ],
  ...[
    "--pkg-types library",
    "--pkg-relationships direct",
    "--vuln-severity-source nvd",
    "--db-repository example.invalid/db",
    "--skip-db-update",
    "--offline-scan",
  ].map((option) => [
    `forbidden option ${option.split(" ")[0]} fails`,
    {
      edit: {
        "scripts/ci.ps1": (t) =>
          t.replace("--scanners vuln --severity", `${option} --scanners vuln --severity`),
      },
    },
    "gate",
    1,
    `scripts/ci.ps1: forbidden Trivy option(s): ${option.split(" ")[0]}`,
  ]),
  // Short Trivy options -c (--config) / -s (--severity) (security follow-up L-A).
  ...[
    ["-s HIGH,CRITICAL", "-s"],
    ["-c /src/other.yaml", "-c"],
    ["-sHIGH", "-sHIGH"],
    ["-s=HIGH", "-s=HIGH"],
    ["-qs HIGH", "-qs"],
  ].map(([option, shown]) => [
    `short option ${option.split(" ")[0]} on the vulnerability scan fails (ci.sh)`,
    {
      edit: {
        "scripts/ci.sh": (t) =>
          t.replace("--scanners vuln --severity", `${option} --scanners vuln --severity`),
      },
    },
    "gate",
    1,
    `scripts/ci.sh: short Trivy option(s) not allowed: ${shown}`,
  ]),
  [
    "short -c on the Trivy docker command fails (ci.ps1)",
    {
      edit: {
        "scripts/ci.ps1": (t) =>
          t.replace("@cacheArgs $TrivyImage @args", "@cacheArgs $TrivyImage -c /src/x.yaml @args"),
      },
    },
    "main",
    1,
    "scripts/ci.ps1: short Trivy option(s) not allowed: -c",
  ],
  [
    "short -s on a continuation line of a Trivy command fails (ci.sh)",
    {
      edit: {
        "scripts/ci.sh": (t) =>
          t.replace(
            'trivy "${TRIVY_FS[@]}" --scanners vuln',
            'trivy "${TRIVY_FS[@]}" \\\n    -s CRITICAL --scanners vuln',
          ),
      },
    },
    "gate",
    1,
    "scripts/ci.sh: short Trivy option(s) not allowed: -s",
  ],
  [
    "short -c in the Trivy option array fails (ci.sh)",
    {
      edit: {
        "scripts/ci.sh": (t) =>
          t.replace(
            "  --include-dev-deps --skip-dirs",
            "  --include-dev-deps -c /src/x.yaml --skip-dirs",
          ),
      },
    },
    "main",
    1,
    "scripts/ci.sh: short Trivy option(s) not allowed: -c",
  ],
  [
    "quoted short -s in the Trivy option array fails (ci.ps1)",
    {
      edit: {
        "scripts/ci.ps1": (t) =>
          t.replace("'--include-dev-deps', ", "'--include-dev-deps', '-s', 'CRITICAL', "),
      },
    },
    "gate",
    1,
    "scripts/ci.ps1: short Trivy option(s) not allowed: -s",
  ],
  [
    "quoted short -c in another argument array fails (ci.ps1)",
    {
      edit: {
        "scripts/ci.ps1": (t) =>
          t.replace(
            "function Invoke-Trivy {",
            "$Extra = @(\"-c\", 'x.yaml')\nfunction Invoke-Trivy {",
          ),
      },
    },
    "main",
    1,
    "scripts/ci.ps1: short Trivy option(s) not allowed: -c",
  ],
  [
    "short options of other commands are not flagged",
    {
      edit: {
        "scripts/ci.sh": (t) =>
          t.replace(
            "trivy_vulnerabilities() {",
            "bash -c 'true'; [ -s x ] || true\ntrivy_vulnerabilities() {",
          ),
      },
    },
    "main",
    0,
    "trivyIgnore EX-99",
  ],
  // No trivyIgnore at all (the state since EX-04 was removed): nothing is accepted.
  [
    "no trivyIgnore and no HIGH/CRITICAL passes (gate)",
    { trivyIgnore: undefined, vulns: [vuln("CVE-2099-0100", "MEDIUM")] },
    "gate",
    0,
    [
      "HIGH/CRITICAL findings: 0",
      "PASS: no HIGH/CRITICAL finding outside approved exceptions (0 accepted)",
    ],
  ],
  [
    "no trivyIgnore and a CRITICAL finding fails (gate)",
    { trivyIgnore: undefined },
    "gate",
    1,
    "CVE-2099-0001 pkg:npm/demo@1.0.0 (CRITICAL) is not covered",
  ],
  [
    "no trivyIgnore passes the exception gate (main)",
    { trivyIgnore: undefined },
    "main",
    0,
    "EX-99",
  ],
];

let failed = 0;
for (const [name, changes, mode, code, text] of cases) {
  const fixture = { ...baseFixture(), ...changes };
  const dir = build(fixture);
  try {
    const r = run(dir, mode, fixture.env);
    const ok = r.code === code && [text].flat().every((s) => r.out.includes(s));
    if (!ok) failed++;
    const label = Array.isArray(mode) ? "args" : mode;
    console.log(`${ok ? "ok  " : "FAIL"} ${name} (${label}: exit ${r.code}, expected ${code})`);
    if (!ok) console.log(r.out.replace(/^/gm, "     | "));
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
}
console.log(
  `check-exceptions self-test (today = ${TODAY} UTC, fixed for all cases): ${cases.length - failed} passed, ${failed} failed`,
);
process.exit(failed === 0 ? 0 : 1);
