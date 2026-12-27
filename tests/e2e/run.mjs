#!/usr/bin/env node
// @ts-check
/**
 * End-to-end tests against the real host (M1 T09c). One command: starts a disposable stack, runs Playwright, always
 * removes the stack.
 *
 *   pnpm e2e                         all suites: Chromium, and the main path in Firefox and WebKit
 *   pnpm e2e --project chromium      Playwright arguments are passed on
 *   pnpm e2e:screens                 the screenshots for approval (tests/e2e/test-results/screens)
 *   pnpm e2e:clean                   removes what a killed run left behind
 *
 * The stack is the demo's (deploy/compose.demo.yml: the image, PostgreSQL 18, HTTPS on localhost) with its own project,
 * images, volumes and port. The password is new for each run and only in the memory of this process and its child.
 *
 * Exit code 69: the tests could not run (no Docker, no working browser). CI reports it as "FAIL (NOT RUN)".
 */
import { spawn } from "node:child_process";
import { randomBytes } from "node:crypto";
import { existsSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { createRequire } from "node:module";
import { createServer } from "node:net";
import { tmpdir } from "node:os";
import { dirname, join, relative } from "node:path";
import { fileURLToPath } from "node:url";
import { inflateRawSync } from "node:zlib";

const here = dirname(fileURLToPath(import.meta.url));
const root = join(here, "..", "..");
const results = join(here, "test-results");
const sessions = join(here, ".auth");
// CI uploads the results of a failed run, and only if this file is there: they were searched and held no secret.
const scanPassed = join(results, "scan-passed");
const lock = join(tmpdir(), "alias-crm-e2e.lock");
const project = "alias-crm-e2e";
const images = ["alias-crm-host:e2e", "alias-crm-demo-tools:e2e"];
const browsers = ["chromium", "firefox", "webkit"];
const playwrightCli = join(
  dirname(createRequire(import.meta.url).resolve("@playwright/test/package.json")),
  "cli.js",
);

class NotRunError extends Error {}

let interrupted = false;
for (const signal of /** @type {const} */ (["SIGINT", "SIGTERM"])) {
  // The child gets the signal too and ends; this process stays to remove the stack.
  process.on(signal, () => {
    interrupted = true;
  });
}

/** Every known secret of this run. `secretsKnown`: the list is complete, so a search with it proves something. */
/** @type {string[]} */
const secrets = [];
let secretsKnown = false;

/**
 * A session cookie with any value: "name=value" as in a header, or name and value as in a saved session or a printed
 * object, also with the signs and line numbers of a comparison or a piece of code between them. The tests that sign in
 * with the form have sessions that nobody lists.
 */
const sessionCookie =
  /(__Host-alias\.session(?:=|\\?["']?\s*,[\s\d+|>-]*\\?["']?value\\?["']?\s*:\s*\\?["']?))[^\s;,"'\\]+/g;
/**
 * Any session cookie or antiforgery token of the host, also without its name: ASP.NET Core Data Protection starts every
 * value with these characters. The saved sessions are read only after the tests, too late for the live output.
 */
const protectedValue = /CfDJ8[\w-]{20,}/g;
const colours = new RegExp(`${String.fromCharCode(27)}\\[[0-9;]*m`, "g");

/** @param {string} text */
function redact(text) {
  /** @param {string} value */
  const replaced = (value) =>
    secrets
      .filter((secret) => secret !== "")
      .reduce((rest, secret) => rest.replaceAll(secret, "***"), value)
      .replace(sessionCookie, "$1***")
      .replace(protectedValue, "***");
  // A colour inside a secret (the marked difference of two texts) must not hide it: then the line loses its colours.
  const plain = text.replace(colours, "");
  const clean = replaced(plain);
  return clean === plain ? text : clean;
}

/**
 * Passes the output on line by line, without the secrets. Objects are printed on several lines: a line is held back while
 * it ends with the name of the session cookie, so the value on the next line is found.
 * @param {import("node:stream").Readable} from @param {NodeJS.WritableStream} to
 */
function passOn(from, to) {
  let rest = "";
  from.setEncoding("utf8").on("data", (chunk) => {
    rest += chunk;
    let end = rest.lastIndexOf("\n") + 1;
    const lines = rest.slice(0, end).split("\n");
    if (/__Host-alias\.session\W*$/.test((lines.at(-2) ?? "").replace(colours, "")))
      end -= (lines.at(-2) ?? "").length + 1;
    if (end > 0) to.write(redact(rest.slice(0, end)));
    rest = rest.slice(end);
  });
  from.on("end", () => to.write(redact(rest)));
}

/**
 * @param {string} command
 * @param {string[]} args
 * @param {{ env?: Record<string, string>, input?: string, capture?: boolean, quiet?: boolean, redacted?: boolean }} [options]
 * `redacted`: the output is shown at once, but without secrets, and it is returned too.
 * @returns {Promise<{ code: number, output: string }>}
 */
function run(
  command,
  args,
  { env = {}, input, capture = false, quiet = false, redacted = false } = {},
) {
  return new Promise((resolve, reject) => {
    const child = spawn(command, args, {
      cwd: here,
      env: { ...process.env, ...env },
      stdio: [
        input === undefined ? "ignore" : "pipe",
        capture || redacted ? "pipe" : "inherit",
        redacted ? "pipe" : quiet ? "ignore" : "inherit",
      ],
    });
    let output = "";
    child.stdout?.setEncoding("utf8").on("data", (chunk) => (output += chunk));
    if (redacted && child.stdout && child.stderr) {
      passOn(child.stdout, process.stdout);
      passOn(child.stderr, process.stderr);
    }
    child.stdin?.end(input);
    child.on("error", reject);
    child.on("close", (code) => resolve({ code: code ?? 1, output }));
  });
}

/** @type {Record<string, string>} */
const composeEnv = {};
/** @param {string[]} args @param {Parameters<typeof run>[2]} [options] */
const compose = (args, options = {}) =>
  run(
    "docker",
    [
      ...["compose", "--project-name", project],
      ...[
        "--file",
        join(root, "deploy", "compose.demo.yml"),
        "--file",
        join(here, "compose.e2e.yml"),
      ],
      ...args,
    ],
    { ...options, env: composeEnv },
  );

/** @param {string} what @param {Promise<{ code: number, output: string }>} step */
async function must(what, step) {
  const { code, output } = await step;
  if (interrupted) throw new Error("Interrupted.");
  if (code !== 0) throw new Error(`${what} failed (exit code ${String(code)}).`);
  return output;
}

/**
 * Nothing below may reach the owner's demo: every name in the merged configuration must be ours.
 * @returns {Promise<string>} the image of the database
 */
async function checkNames() {
  const config = JSON.parse(
    await must(
      "Reading the compose files",
      compose(["--profile", "*", "config", "--format", "json"], { capture: true }),
    ),
  );
  const names = [
    config.name,
    ...Object.values(config.volumes).map((/** @type {{ name: string }} */ v) => v.name),
    ...Object.values(config.networks).map((/** @type {{ name: string }} */ n) => n.name),
  ];
  const foreign = names.filter((name) => !name.startsWith(project));
  for (const [name, service] of Object.entries(config.services)) {
    if (name !== "db" && !images.includes(service.image)) foreign.push(service.image);
  }
  if (foreign.length > 0)
    throw new Error(`Not a name of the end-to-end tests: ${foreign.join(", ")}`);
  return config.services.db.image;
}

/**
 * Every secret that the stack generated for itself (tools/Alias.DemoSetup/DemoSecrets.cs), only to search the results
 * for them. The database image is used because it has a shell tool that reads files; the others have none.
 * @param {string} image @returns {Promise<string[]>}
 */
async function stackSecrets(image) {
  const volume = `${project}_secrets`;
  // Otherwise "docker run" would create it.
  await must(
    "Finding the secrets",
    run("docker", ["volume", "inspect", volume], { capture: true, quiet: true }),
  );
  // grep, not cat: the files have no newline at the end.
  const text = await must(
    "Reading the secrets",
    run(
      "docker",
      [
        ...["run", "--rm", "--log-driver", "none", "--network", "none", "--read-only"],
        ...["--cap-drop", "ALL", "--security-opt", "no-new-privileges:true"],
        ...["--user", "1654:1654", "--volume", `${volume}:/secrets:ro`, "--entrypoint", "grep"],
        ...[image, "-rh", "", "/secrets"],
      ],
      { capture: true },
    ),
  );
  const tokens = new Set(text.match(/(?<![0-9a-f])[0-9a-f]{48}(?![0-9a-f])/g));
  const typed = text.match(/(?<![\w-])[A-Za-z2-9]{5}(?:-[A-Za-z2-9]{5}){3}(?![\w-])/g) ?? [];
  const key =
    /-----BEGIN PRIVATE KEY-----\s+([^-]+?)\s+-----END/.exec(text)?.[1]?.split(/\s+/) ?? [];
  // Four database passwords, the shared password, the key of the certificate. Anything else: the format has changed, and
  // a search with an incomplete list would prove nothing.
  if (tokens.size !== 4 || typed.length !== 1 || key.length === 0)
    throw new Error("The secrets of the stack do not have the expected format.");
  return [...tokens, ...typed, ...key];
}

/** @param {string} text */
const holdsSecret = (text) =>
  secrets.some((secret) => secret !== "" && text.includes(secret)) ||
  text.search(sessionCookie) >= 0 ||
  text.search(protectedValue) >= 0;

/**
 * The stack did not start: keeps the log of all its containers, and shows which one failed and its last lines.
 */
async function explainFailedStart() {
  const { output } = await compose(["ps", "--all", "--format", "json"], { capture: true });
  const failed = output
    .split("\n")
    .filter((line) => line.trim() !== "")
    .map((line) => JSON.parse(line))
    .filter(
      ({ Service, State, ExitCode, Health }) =>
        State !== "created" &&
        (ExitCode !== 0 ||
          (Health !== "" && Health !== "healthy") ||
          (State !== "running" && ["db", "host"].includes(Service))),
    );
  for (const { Service, State, ExitCode, Health } of failed) {
    console.error(
      `Did not start: ${Service} (${State}, exit code ${String(ExitCode)}${Health ? `, ${Health}` : ""})`,
    );
  }
  if (!secretsKnown) {
    console.error("The logs are not kept: without the list of secrets they cannot be searched.");
    return;
  }
  const all = await compose(["logs", "--no-color"], { capture: true });
  // Deleted at the end if it holds a secret, like every other result.
  writeFileSync(join(results, "host.log"), all.output);
  for (const { Service } of failed) {
    const { output: tail } = await compose(["logs", "--no-color", "--tail", "60", Service], {
      capture: true,
    });
    console.error(
      holdsSecret(tail) ? `The log of ${Service} is not shown: it contains a secret.` : tail,
    );
  }
}

async function removeStack() {
  const down = await compose([
    "--profile",
    "*",
    "--progress",
    "quiet",
    "down",
    "--volumes",
    "--timeout",
    "5",
  ]);
  // Tags only; the build cache keeps the next run fast. Missing images are not an error.
  await run("docker", ["image", "rm", "--force", ...images], { capture: true, quiet: true });
  rmSync(sessions, { recursive: true, force: true });
  return down.code === 0;
}

/** Starts and closes each browser. Fails when one is missing, or a system library of it (Linux). */
async function checkBrowsers() {
  const script = `
    const playwright = require(process.argv[1]);
    (async () => {
      for (const name of process.argv.slice(2)) await (await playwright[name].launch()).close();
    })().catch((error) => { console.error(error.message); process.exit(1); });`;
  const library = createRequire(import.meta.url).resolve("@playwright/test");
  const { code } = await run(process.execPath, ["--eval", script, library, ...browsers]);
  if (interrupted) throw new Error("Interrupted.");
  if (code !== 0) {
    throw new NotRunError(
      "a browser does not start. On Linux: pnpm --filter @alias/e2e exec playwright install-deps",
    );
  }
}

function takeLock() {
  if (existsSync(lock)) {
    const pid = Number(readFileSync(lock, "utf8"));
    let alive = false;
    try {
      process.kill(pid, 0);
      alive = true;
    } catch {
      // That run is gone.
    }
    if (alive)
      throw new Error(
        `Another end-to-end run is active on this computer (process ${String(pid)}).`,
      );
    rmSync(lock, { force: true });
  }
  writeFileSync(lock, String(process.pid), { flag: "wx" });
}

/** @returns {Promise<number>} */
const freePort = () =>
  new Promise((resolve, reject) => {
    const server = createServer().on("error", reject);
    server.listen(0, "127.0.0.1", () => {
      const address = server.address();
      server.close(() => resolve(typeof address === "object" && address ? address.port : 0));
    });
  });

/** The entries of a zip file (traces), unpacked. @param {Buffer} zip @returns {Buffer[]} */
function unzip(zip) {
  const entries = [];
  const end = zip.lastIndexOf("PK\x05\x06", undefined, "latin1");
  if (end < 0) throw new Error("A trace is incomplete and cannot be searched for secrets.");
  let at = zip.readUInt32LE(end + 16);
  while (zip.readUInt32LE(at) === 0x02014b50) {
    const size = zip.readUInt32LE(at + 20);
    const local = zip.readUInt32LE(at + 42);
    const start = local + 30 + zip.readUInt16LE(local + 26) + zip.readUInt16LE(local + 28);
    const data = zip.subarray(start, start + size);
    entries.push(zip.readUInt16LE(at + 10) === 0 ? data : inflateRawSync(data));
    at += 46 + zip.readUInt16LE(at + 28) + zip.readUInt16LE(at + 30) + zip.readUInt16LE(at + 32);
  }
  return entries;
}

/**
 * The results are kept (locally and by CI): deletes every file that contains a secret of the stack or a session.
 */
function removeLeaks() {
  const leaks = [];
  for (const entry of readdirSync(results, { recursive: true, withFileTypes: true })) {
    if (!entry.isFile()) continue;
    const file = join(entry.parentPath, entry.name);
    const content = readFileSync(file);
    const parts = file.endsWith(".zip") ? unzip(content) : [content];
    if (parts.some((part) => holdsSecret(part.toString("latin1")))) {
      rmSync(file);
      leaks.push(relative(here, file));
    }
  }
  return leaks;
}

/** @returns {string[]} cookie values of the saved sessions */
function sessionSecrets() {
  if (!existsSync(sessions)) return [];
  return readdirSync(sessions).flatMap((file) =>
    JSON.parse(readFileSync(join(sessions, file), "utf8")).cookies.map(
      (/** @type {{ value: string }} */ cookie) => cookie.value,
    ),
  );
}

/**
 * The run itself, between the clean-up before and after it.
 * @param {{ screens: boolean, playwrightArgs: string[], databaseImage: string, erpSecrets: string[] }} options
 * @returns {Promise<number>} exit code
 */
async function runTests({ screens, playwrightArgs, databaseImage, erpSecrets }) {
  // The screenshots stay until the next `pnpm e2e:screens`.
  for (const old of ["failures", "host.log", ...(screens ? ["screens"] : [])]) {
    rmSync(join(results, old), { recursive: true, force: true });
  }
  mkdirSync(results, { recursive: true });
  // The version of @playwright/test fixes the browser versions. Other tools' browsers are left alone.
  const install = await run(
    process.execPath,
    [playwrightCli, "install", "--only-shell", ...browsers],
    { env: { PLAYWRIGHT_SKIP_BROWSER_GC: "1" } },
  );
  if (interrupted) throw new Error("Interrupted.");
  if (install.code !== 0) throw new NotRunError("the browsers could not be downloaded.");
  await checkBrowsers();
  console.log("Building the images and starting the host...");
  await must("Building the images", compose(["--progress", "quiet", "build"]));
  const up = await compose([
    ...["--progress", "quiet", "up", "--detach", "--no-build"],
    ...["--wait", "--wait-timeout", "300", "host"],
  ]);
  if (interrupted) throw new Error("Interrupted.");
  try {
    secrets.push(...erpSecrets, ...(await stackSecrets(databaseImage)));
    secretsKnown = true;
  } catch (error) {
    if (up.code === 0) throw error;
    console.error(error instanceof Error ? error.message : String(error));
  }
  if (up.code !== 0) {
    await explainFailedStart().catch((/** @type {unknown} */ error) => {
      console.error(`The logs could not be read: ${String(error)}`);
    });
    throw new Error(`Starting the host failed (exit code ${String(up.code)}).`);
  }
  await must(
    "Adding the test data",
    compose(
      [
        "exec",
        "--no-TTY",
        "db",
        "sh",
        "-c",
        'PGPASSWORD="$(cat /run/alias/superuser-password)" exec psql --quiet --set=ON_ERROR_STOP=1 --host=127.0.0.1 --username=postgres --dbname="$POSTGRES_DB"',
      ],
      { input: readFileSync(join(here, "fixture.sql"), "utf8"), redacted: true },
    ),
  );
  const password = (
    await must(
      "Reading the password",
      compose(
        ["--progress", "quiet", "run", "--rm", "--no-deps", "--no-TTY", "show", "show-password"],
        { capture: true },
      ),
    )
  ).trim();
  if (!secrets.includes(password)) secrets.push(password);
  // A second protection for the public log: GitHub replaces the password in everything that follows.
  if (process.env["GITHUB_ACTIONS"] === "true") console.log(`::add-mask::${password}`);

  const { code, output } = await run(process.execPath, [playwrightCli, "test", ...playwrightArgs], {
    env: {
      ALIAS_E2E_URL: `https://localhost:${composeEnv["ALIAS_DEMO_PORT"]}`,
      ALIAS_E2E_PASSWORD: password,
      // Always set: a value of the shell must not change what runs.
      ALIAS_E2E_SCREENS: screens ? "1" : "",
      // The output goes through this process, so Playwright cannot see the terminal itself.
      ...(process.stdout.isTTY && !process.env["NO_COLOR"] ? { FORCE_COLOR: "1" } : {}),
    },
    redacted: true,
  });
  const missing = playwrightArgs.length > 0 ? [] : projectsWithoutTests(output, screens);
  if (missing.length > 0) console.error(`No test ran in: ${missing.join(", ")}.`);
  if (code !== 0) {
    const log = await compose(["logs", "--no-color", "host"], { capture: true });
    writeFileSync(join(results, "host.log"), log.output);
  }
  return code === 0 && missing.length > 0 ? 1 : code;
}

/**
 * A run without arguments must have run every project: a wrong filter must not make an empty run green.
 * @param {string} output @param {boolean} screens
 */
function projectsWithoutTests(output, screens) {
  // Written by support/project-count.ts. No line: nothing is proven, so every project is missing.
  const line = [...output.matchAll(/^Tests per project: (.*)$/gm)].at(-1)?.[1] ?? "";
  const counts = new Map(
    line.split(" ").map((part) => /** @type {[string, string]} */ (part.split("="))),
  );
  return (screens ? ["sessions", "screens"] : ["sessions", ...browsers]).filter(
    (name) => !(Number(counts.get(name)) > 0),
  );
}

/** @param {string[]} args */
async function main(args) {
  const screens = args[0] === "--screens";
  rmSync(scanPassed, { force: true });
  const docker = await run("docker", ["info", "--format", "{{.ServerVersion}}"], {
    capture: true,
  }).catch(() => ({ code: 1 }));
  if (docker.code !== 0) throw new NotRunError("Docker is not installed or not running.");
  takeLock();
  let code = 1;
  let started = false;
  try {
    composeEnv["ALIAS_DEMO_PORT"] = String(await freePort());
    composeEnv["ALIAS_DEMO_ERP_ATLAS"] = randomBytes(24).toString("hex");
    composeEnv["ALIAS_DEMO_ERP_OASIS"] = randomBytes(24).toString("hex");
    const databaseImage = await checkNames();
    started = true;
    if (!(await removeStack())) throw new Error("An old test stack could not be removed.");
    if (args[0] === "--clean") {
      code = 0;
    } else {
      code = await runTests({
        screens,
        playwrightArgs: screens ? args.slice(1) : args,
        databaseImage,
        erpSecrets: [composeEnv["ALIAS_DEMO_ERP_ATLAS"], composeEnv["ALIAS_DEMO_ERP_OASIS"]],
      });
    }
  } catch (error) {
    code = report(error);
  }

  // Whatever happened, and whatever fails here: the stack goes, the lock goes, the results are searched.
  /** @param {string} what @param {() => void | Promise<void>} step */
  const always = async (what, step) => {
    try {
      await step();
      return true;
    } catch (error) {
      console.error(`${what}: ${redact(error instanceof Error ? error.message : String(error))}`);
      if (code === 0) code = 1;
      return false;
    }
  };
  const sessionsKnown = await always("The saved sessions could not be read", () => {
    secrets.push(...sessionSecrets());
  });
  await always("The test stack could not be removed. Run: pnpm e2e:clean", async () => {
    if (started && !(await removeStack())) throw new Error("docker compose down failed");
  });
  await always("The lock could not be removed", () => {
    rmSync(lock, { force: true });
  });
  await always("The results are not proven to be free of secrets", () => {
    if (!existsSync(results)) return;
    const leaks = removeLeaks();
    if (leaks.length > 0) throw new Error(`deleted, a secret was inside:\n  ${leaks.join("\n  ")}`);
    if (secretsKnown && sessionsKnown) writeFileSync(scanPassed, "");
  });
  if (args[0] === "--clean" && code === 0) console.log("The test stack is removed.");
  return interrupted ? 130 : code;
}

/** @param {unknown} error @returns {number} exit code */
function report(error) {
  const notRun = error instanceof NotRunError;
  const message = error instanceof Error ? error.message : String(error);
  console.error(`ERROR: ${notRun ? "NOT RUN: " : ""}${redact(message)}`);
  return notRun ? 69 : 1;
}

try {
  process.exitCode = await main(process.argv.slice(2));
} catch (error) {
  process.exitCode = report(error);
}
