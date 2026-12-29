// "container scan (host image)" gate (called by scripts/ci.sh and scripts/ci.ps1; docs/REVIEW-GATES.md section 1).
// Builds target `host` of deploy/crm-host.Dockerfile from the checked-out tree and scans that image with the pinned Trivy
// (vulnerabilities and secrets). FAILS on every HIGH or CRITICAL finding, also when no fix exists. There is no exception
// mechanism: docs/exceptions.json covers development dependencies only, and this image is shipped.
//
// Exit codes: 0 pass; 1 fail (also a failed build or scan, and a report that is unreadable, incomplete or about another
// image); 69 Docker is missing or not running (reported as "FAIL (NOT RUN)").
//
// The image gets a random tag that belongs to this run, and is always used by its id. The tag is needed for a safe
// clean-up: an identical image can already exist (the demo, the end-to-end tests), and `docker image rm <id>` could remove
// its tag. Removing our tag deletes the image only if nobody else uses it. No container or volume of the host is created.
// Trivy reads the image from a file (`docker save`), so it gets neither the Docker socket nor the repository.
// Licences are not checked here (docs/REVIEW-GATES.md section 1).
// Self-test: node scripts/container-scan.test.mjs (run by the same gate).
import { spawn } from "node:child_process";
import { randomBytes } from "node:crypto";
import { mkdirSync, mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const SEVERITIES = ["UNKNOWN", "LOW", "MEDIUM", "HIGH", "CRITICAL"];
const BLOCKING = new Set(["HIGH", "CRITICAL"]);
/** What a complete report of the host image lists: Trivy result type and target. */
const EXPECTED = [
  ["ubuntu", /./, "the packages of the base system"],
  ["dotnet-core", /^opt\/alias\/app\/Alias\.Crm\.Host\.deps\.json$/, "the packages of the host"],
  [
    "dotnet-core",
    /^usr\/share\/dotnet\/shared\/Microsoft\.NETCore\.App\/.+\.deps\.json$/,
    "the .NET runtime",
  ],
  [
    "dotnet-core",
    /^usr\/share\/dotnet\/shared\/Microsoft\.AspNetCore\.App\/.+\.deps\.json$/,
    "the ASP.NET Core runtime",
  ],
];

class NotRunError extends Error {}

let interrupted = false;

/** Runs a command. `capture`: returns its standard output instead of showing it. */
function run(command, args, { capture = false, quiet = false } = {}) {
  return new Promise((resolve, reject) => {
    const child = spawn(command, args, {
      cwd: root,
      stdio: ["ignore", capture ? "pipe" : "inherit", quiet ? "ignore" : "inherit"],
    });
    let output = "";
    child.stdout?.setEncoding("utf8").on("data", (chunk) => (output += chunk));
    child.on("error", reject);
    child.on("close", (code) => resolve({ code: code ?? 1, output }));
  });
}

async function must(what, step) {
  const { code, output } = await step;
  if (interrupted) throw new Error("Interrupted.");
  if (code !== 0) throw new Error(`${what} failed (exit code ${code}).`);
  return output;
}

const isObject = (x) => x !== null && typeof x === "object" && !Array.isArray(x);

/**
 * Evaluates a Trivy JSON report. `layers`: the layer digests of the scanned image, from Docker.
 * Returns every finding and every reason to fail; the gate passes only if `errors` is empty.
 */
export function evaluate(text, layers) {
  const errors = [];
  const findings = [];
  let report;
  try {
    report = JSON.parse(text);
  } catch (error) {
    return { findings, errors: [`the Trivy report is not valid JSON: ${error.message}`] };
  }
  if (
    !isObject(report) ||
    report.SchemaVersion !== 2 ||
    report.ArtifactType !== "container_image" ||
    !Array.isArray(report.Results) ||
    !report.Results.every(isObject)
  )
    return {
      findings,
      errors: ["the report is not a Trivy report of an image (SchemaVersion 2 with Results)"],
    };

  if (
    !Array.isArray(layers) ||
    layers.length === 0 ||
    JSON.stringify(report.Metadata?.DiffIDs) !== JSON.stringify(layers)
  )
    errors.push("the report is not about the image that was built (different layers)");
  // Trivy finds nothing in a distribution without security updates.
  if (report.Metadata?.OS?.EOSL === true)
    errors.push("the base system is out of support, so its vulnerabilities are not known");
  for (const [type, target, what] of EXPECTED)
    if (
      !report.Results.some(
        (r) =>
          r.Type === type &&
          target.test(r.Target) &&
          Array.isArray(r.Packages) &&
          r.Packages.length > 0,
      )
    )
      errors.push(`the report does not list ${what}`);

  for (const r of report.Results) {
    if (Array.isArray(r.ModifiedFindings) && r.ModifiedFindings.length > 0)
      errors.push(`${r.Target}: the report has suppressed findings`);
    for (const kind of ["Vulnerabilities", "Secrets"]) {
      if (!(kind in r)) continue;
      if (!Array.isArray(r[kind])) {
        errors.push(`${r.Target}: ${kind} is not a list`);
        continue;
      }
      for (const f of r[kind]) {
        const severity = String(f?.Severity).toUpperCase();
        // Never the matched text of a secret.
        const what =
          kind === "Secrets"
            ? `secret ${f?.RuleID}, line ${f?.StartLine}`
            : `${f?.VulnerabilityID} ${f?.PkgName} ${f?.InstalledVersion}, fixed in: ${f?.FixedVersion || "no fix"}`;
        if (!SEVERITIES.includes(severity))
          errors.push(`${r.Target}: unknown severity ${JSON.stringify(f?.Severity)} (${what})`);
        findings.push({ kind, severity, text: `${r.Target}: ${what}` });
        if (BLOCKING.has(severity)) errors.push(`${severity} ${r.Target}: ${what}`);
      }
    }
  }
  return { findings, errors };
}

/** Scans the image with this id. Throws if the scan does not complete. */
export async function scan(id, folder) {
  const layers = JSON.parse(
    await must(
      "Reading the image",
      run("docker", ["image", "inspect", "--format", "{{json .RootFS.Layers}}", id], {
        capture: true,
      }),
    ),
  );
  await must(
    "Exporting the image",
    run("docker", ["image", "save", "--output", path.join(folder, "image.tar"), id]),
  );
  const image = readFileSync(path.join(root, "scripts/tool-images.env"), "utf8").match(
    /^TRIVY_IMAGE=(\S+@sha256:[0-9a-f]{64})\s*$/m,
  )?.[1];
  if (!image)
    throw new Error("TRIVY_IMAGE with a digest was not found in scripts/tool-images.env.");
  // The vulnerability database is shared with the other Trivy gates (same rule as trivy_cache_args in ci.sh).
  const cache = process.env.TRIVY_CACHE_DIR;
  if (cache) mkdirSync(cache, { recursive: true });
  const user =
    cache && process.platform === "linux"
      ? ["--user", `${process.getuid()}:${process.getgid()}`]
      : [];
  const report = await must(
    "The Trivy scan",
    run(
      "docker",
      [
        ...["run", "--rm", "--security-opt", "no-new-privileges:true", ...user],
        ...["--volume", `${folder}:/scan:ro`],
        ...["--volume", `${cache ? path.resolve(cache) : "alias-trivy-cache"}:/cache`],
        ...[image, "image", "--input", "/scan/image.tar", "--cache-dir", "/cache"],
        // The analysis of the layers stays in memory: nothing about this image is added to the shared cache.
        ...["--cache-backend", "memory", "--disable-telemetry", "--skip-version-check"],
        ...["--quiet", "--timeout", "10m", "--ignorefile=", "--scanners", "vuln,secret"],
        ...["--severity", "UNKNOWN,LOW,MEDIUM,HIGH,CRITICAL"],
        ...["--format", "json", "--list-all-pkgs"],
      ],
      { capture: true },
    ),
  );
  return { report, layers };
}

/** Shows the result. Returns the exit code. */
export function show({ findings, errors }) {
  for (const [kind, label] of [
    ["Vulnerabilities", "vulnerabilities"],
    ["Secrets", "secrets"],
  ]) {
    const count = (s) => findings.filter((f) => f.kind === kind && f.severity === s).length;
    console.log(
      `${label.padEnd(16)} ${SEVERITIES.toReversed()
        .map((s) => `${s} ${count(s)}`)
        .join(", ")}`,
    );
  }
  // Every secret is shown, whatever its severity; of the vulnerabilities only the blocking ones, below.
  for (const f of findings)
    if (f.kind === "Secrets" && !BLOCKING.has(f.severity)) console.log(`${f.severity} ${f.text}`);
  for (const error of errors) console.log(`FAIL: ${error}`);
  if (errors.length === 0) console.log("PASS: no HIGH or CRITICAL finding in the host image");
  return errors.length === 0 ? 0 : 1;
}

async function main() {
  const docker = await run("docker", ["info", "--format", "{{.ServerVersion}}"], {
    capture: true,
  }).catch(() => ({ code: 1 }));
  if (docker.code !== 0) throw new NotRunError("Docker is not installed or not running.");

  const folder = mkdtempSync(path.join(tmpdir(), "alias-container-scan-"));
  const tag = `alias-container-scan:${randomBytes(8).toString("hex")}`;
  let code = 1;
  try {
    const idFile = path.join(folder, "id");
    // No attestations: the id is then that of the image itself, not of an index with build times.
    await must(
      "Building the image",
      run("docker", [
        ...["build", "--file", "deploy/crm-host.Dockerfile", "--target", "host", "--load"],
        ...["--provenance=false", "--sbom=false", "--quiet"],
        ...["--tag", tag, "--iidfile", idFile, "."],
      ]),
    );
    const id = readFileSync(idFile, "utf8").trim();
    if (!/^sha256:[0-9a-f]{64}$/.test(id)) throw new Error("The build gave no image id.");
    const { report, layers } = await scan(id, folder);
    code = show(evaluate(report, layers));
  } catch (error) {
    console.error(`FAIL: ${error.message}`);
  }
  // Whatever happened: our tag and the exported image go, and a failed clean-up is a failure.
  const left = await run("docker", ["image", "ls", "--quiet", tag], { capture: true });
  if (left.code !== 0 || left.output.trim() !== "") {
    const removed = await run("docker", ["image", "rm", tag], { capture: true });
    if (removed.code !== 0) {
      console.error(`FAIL: the image could not be removed. Run: docker image rm ${tag}`);
      code = 1;
    }
  }
  rmSync(folder, { recursive: true, force: true });
  return interrupted ? 130 : code;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  // The child gets the signal too and ends; this process stays to clean up.
  for (const signal of ["SIGINT", "SIGTERM"]) process.on(signal, () => (interrupted = true));
  try {
    process.exitCode = await main();
  } catch (error) {
    const notRun = error instanceof NotRunError;
    console.error(`${notRun ? "NOT RUN" : "FAIL"}: ${error.message}`);
    process.exitCode = notRun ? 69 : 1;
  }
}
