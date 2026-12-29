// Self-test for scripts/container-scan.mjs: the evaluation of the Trivy report must be able to fail.
// Plain node, no Docker. Run: node scripts/container-scan.test.mjs (first step of the gate "container scan (host image)").
import { evaluate } from "./container-scan.mjs";

const LAYERS = ["sha256:aa", "sha256:bb"];
const runtime = "usr/share/dotnet/shared";
const packages = [{ Name: "p", Version: "1.0.0" }];
const finding = (severity, more = {}) => ({
  VulnerabilityID: "CVE-2099-0001",
  PkgName: "p",
  InstalledVersion: "1.0.0",
  FixedVersion: "1.0.1",
  Severity: severity,
  ...more,
});
const complete = () => ({
  SchemaVersion: 2,
  ArtifactType: "container_image",
  Metadata: { OS: { Family: "ubuntu", Name: "24.04" }, DiffIDs: [...LAYERS] },
  Results: [
    { Target: "image.tar (ubuntu 24.04)", Type: "ubuntu", Packages: packages },
    {
      Target: "opt/alias/app/Alias.Crm.Host.deps.json",
      Type: "dotnet-core",
      Packages: packages,
      Vulnerabilities: [finding("MEDIUM")],
    },
    ...["Microsoft.NETCore.App", "Microsoft.AspNetCore.App"].map((name) => ({
      Target: `${runtime}/${name}/10.0.16/${name}.deps.json`,
      Type: "dotnet-core",
      Packages: packages,
    })),
  ],
});
const secret = (severity) => ({
  Target: "/opt/alias/app/x.json",
  Class: "secret",
  Secrets: [{ RuleID: "rule-x", Severity: severity, StartLine: 3, Match: "matched-text" }],
});

// name, change of the complete report (or the raw text), expected error (null: the gate passes)
const cases = [
  ["complete report without HIGH or CRITICAL", () => {}, null],
  ["LOW secret", (r) => r.Results.push(secret("LOW")), null],
  ["HIGH", (r) => (r.Results[1].Vulnerabilities = [finding("HIGH")]), "HIGH opt/alias"],
  ["CRITICAL", (r) => (r.Results[0].Vulnerabilities = [finding("CRITICAL")]), "CRITICAL image.tar"],
  [
    "HIGH without a fix",
    (r) => (r.Results[0].Vulnerabilities = [finding("HIGH", { FixedVersion: undefined })]),
    "no fix",
  ],
  ["severity in lower case", (r) => (r.Results[0].Vulnerabilities = [finding("high")]), "HIGH"],
  ["HIGH secret", (r) => r.Results.push(secret("HIGH")), "secret rule-x, line 3"],
  [
    "unknown severity",
    (r) => (r.Results[0].Vulnerabilities = [finding("SEVERE")]),
    "unknown severity",
  ],
  ["no severity", (r) => (r.Results[0].Vulnerabilities = [{}]), "unknown severity"],
  ["finding that is null", (r) => (r.Results[0].Vulnerabilities = [null]), "unknown severity"],
  ["findings are not a list", (r) => (r.Results[0].Vulnerabilities = {}), "is not a list"],
  ["suppressed finding", (r) => (r.Results[0].ModifiedFindings = [{}]), "suppressed"],
  ["empty text", "", "not valid JSON"],
  ["cut off", JSON.stringify(complete()).slice(0, -40), "not valid JSON"],
  ["null", "null", "not a Trivy report"],
  ["no results", (r) => delete r.Results, "not a Trivy report"],
  ["other schema", (r) => (r.SchemaVersion = 3), "not a Trivy report"],
  ["report of a folder", (r) => (r.ArtifactType = "filesystem"), "not a Trivy report"],
  ["another image", (r) => (r.Metadata.DiffIDs = ["sha256:cc"]), "different layers"],
  ["no layers", (r) => delete r.Metadata, "different layers"],
  ["base system out of support", (r) => (r.Metadata.OS.EOSL = true), "out of support"],
  ["no base system", (r) => r.Results.splice(0, 1), "the base system"],
  ["no packages of the host", (r) => delete r.Results[1].Packages, "packages of the host"],
  ["no .NET runtime", (r) => r.Results.splice(2, 1), "the .NET runtime"],
  ["no ASP.NET Core runtime", (r) => r.Results.splice(3, 1), "the ASP.NET Core runtime"],
];

let failed = 0;
for (const [name, change, expected] of cases) {
  let text = change;
  if (typeof change === "function") {
    const report = complete();
    change(report);
    text = JSON.stringify(report);
  }
  const result = evaluate(text, LAYERS);
  const ok =
    !JSON.stringify(result).includes("matched-text") &&
    (expected === null
      ? result.errors.length === 0
      : result.errors.length === 1 && result.errors[0].includes(expected));
  if (!ok) {
    failed++;
    console.log(`FAIL ${name}: ${JSON.stringify(result.errors)}`);
  }
}
console.log(`container-scan self-test: ${cases.length - failed} passed, ${failed} failed`);
process.exit(failed === 0 ? 0 : 1);
