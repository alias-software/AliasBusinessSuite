// Self-test for scripts/check-exceptions.mjs (exception gate, Trivy ignore-mechanism guard, `--trivy-gate` evaluator).
// Plain node, no dependency. Each case builds a throw-away repository fixture in the OS temp directory (copies of the
// real check-exceptions.mjs, ci.sh, ci.ps1, workflows and trivy.yaml plus synthetic exceptions, §5 table, lock files
// and Trivy report), runs the script there and checks the exit code and output. Dates are relative to the real UTC
// day, so no ALIAS_EXCEPTIONS_TODAY override is needed (it is refused in CI). Run: node scripts/check-exceptions.test.mjs
import { spawnSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";

const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const dayOffset = (n) => new Date(Date.now() + n * 86400000).toISOString().slice(0, 10);
const PURL = "pkg:npm/demo@1.0.0";

function vuln(id, severity, purl = PURL) {
  const version = purl.split("@").pop();
  return {
    VulnerabilityID: id,
    PkgName: "demo",
    InstalledVersion: version,
    PkgIdentifier: { PURL: purl },
    Severity: severity,
    FixedVersion: "9.9.9",
  };
}

function baseFixture() {
  return {
    expires: dayOffset(30),
    section5: true,
    trivyIgnore: [{ id: "CVE-2099-0001", purl: PURL }],
    exceptionsExtra: "",
    vulns: [vuln("CVE-2099-0001", "CRITICAL"), vuln("CVE-2099-0100", "MEDIUM")],
    nugetResult: true,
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
    ? `| EX-99 (approved 2026-01-01, self-test) | g | s | r | a | ${f.expires} |\n`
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
      Packages: [{ Name: "demo", Version: "1.0.0" }],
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

function run(dir, gate) {
  const env = { ...process.env };
  delete env.ALIAS_EXCEPTIONS_TODAY;
  delete env.GITHUB_STEP_SUMMARY;
  const args = [path.join(dir, "scripts/check-exceptions.mjs")];
  if (gate) args.push("--trivy-gate", path.join(dir, "artifacts/report.json"));
  const r = spawnSync(process.execPath, args, { cwd: dir, env, encoding: "utf8" });
  return { code: r.status, out: `${r.stdout}${r.stderr}` };
}

// [name, fixture changes, mode ("gate" | "main"), expected exit code, text the output must contain]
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
    "non-exact trivyIgnore purl is rejected",
    { trivyIgnore: [{ id: "CVE-2099-0001", purl: "pkg:npm/demo" }] },
    "gate",
    1,
    "is not covered",
  ],
];

let failed = 0;
for (const [name, changes, mode, code, text] of cases) {
  const fixture = { ...baseFixture(), ...changes };
  const dir = build(fixture);
  try {
    const r = run(dir, mode === "gate");
    const ok = r.code === code && r.out.includes(text);
    if (!ok) failed++;
    console.log(`${ok ? "ok  " : "FAIL"} ${name} (${mode}: exit ${r.code}, expected ${code})`);
    if (!ok) console.log(r.out.replace(/^/gm, "     | "));
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
}
console.log(`check-exceptions self-test: ${cases.length - failed} passed, ${failed} failed`);
process.exit(failed === 0 ? 0 : 1);
