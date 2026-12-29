# Developer setup and local gates

Applies from M1 T01 (scaffold). Windows 11 (PowerShell 7 or Git Bash) and Linux are supported. Nothing is installed globally by these steps; versions are pinned in the repository.

## 1. Prerequisites (exact versions)

| Tool | Pinned in | Version |
|---|---|---|
| .NET SDK | `global.json` (`rollForward: disable` — exact version; bump the pin deliberately for SDK patches) | 10.0.405 (runtime 10.0.16) |
| .NET shared runtimes (`Microsoft.NETCore.App`, `Microsoft.AspNetCore.App`) | `DOTNET_RUNTIME_MIN` in `scripts/ci.sh` / `$DotnetRuntimeMin` in `scripts/ci.ps1` | highest installed 10.0.x patch >= 10.0.16 |
| Node.js | `.node-version`, `package.json` `engines` | 24.14.0 |
| pnpm | `package.json` `packageManager` | 12.8.1 |
| Docker Engine (Docker Desktop on Windows, Linux containers) | — | 29.x; must be running for the integration tests, the security gates and e2e |
| gitleaks / Semgrep CE / Trivy | `scripts/tool-images.env` (tag + digest) | v8.30.1 / 1.185.0 / 0.76.2 |

If pnpm 12.8.1 is not installed, run it without a global install through the npm cache, e.g. `npx pnpm@12.8.1 install --frozen-lockfile` (not verified with Corepack on this machine).

Telemetry is switched off by the CI scripts (`DOTNET_CLI_TELEMETRY_OPTOUT`, `TESTINGPLATFORM_TELEMETRY_OPTOUT`, `semgrep --metrics=off`, `trivy --disable-telemetry`). Set the two environment variables in your shell as well if you run `dotnet` directly.

## 2. Run the application

**Quickest start: the demo, [DEMO.md](DEMO.md).** It needs Docker and Git only, and does every step below by itself.

To run from source, follow 2.1 to 2.6 in order, in one PowerShell 7 window at the repository root. Status of this path: written from the code on 2026-12-29. It has **not** yet been run from start to end as one sequence.

The host needs HTTPS. Its cookies are `Secure`, and over plain HTTP sign-in does not work (T09a handover).

### 2.1 Certificate

```powershell
dotnet dev-certs https --trust    # once per computer; Windows asks for confirmation
```

Without `--trust` the browser shows a warning.

### 2.2 Database

A disposable PostgreSQL in Docker, open on this computer only. The image is the one the demo uses (`deploy/compose.demo.yml`). Change `5455` if the port is taken. The passwords live only in this window.

```powershell
function New-Secret { 'Aa1-' + [guid]::NewGuid().ToString('N') }   # printable ASCII, at least 16 characters
$super = New-Secret; $migrator = New-Secret; $app = New-Secret; $reader = New-Secret
$env:POSTGRES_PASSWORD = $super
docker run -d --name alias-dev-pg -p 127.0.0.1:5455:5432 -e POSTGRES_PASSWORD -e POSTGRES_DB=alias_dev_crm `
  postgres:18.6-alpine3.24@sha256:9ba53c7d41ea093baf5c1ba635ba5434c4f979880527d49bb7d9237d3193085b
Remove-Item env:POSTGRES_PASSWORD
docker exec alias-dev-pg pg_isready -h 127.0.0.1    # repeat until "accepting connections"
$db = 'Host=127.0.0.1;Port=5455;Database=alias_dev_crm'
```

The database name must start with `alias_dev_` or `alias_demo_`, or the seeder refuses it.

### 2.3 Roles and migrations

```powershell
dotnet restore AliasBusinessSuite.slnx --locked-mode

$env:ConnectionStrings__AliasAdmin = "$db;Username=postgres;Password=$super"
$env:AliasDatabase__MigratorPassword = $migrator
$env:AliasDatabase__AppPassword = $app
$env:AliasDatabase__AuditReaderPassword = $reader
dotnet run --project src/crm/Alias.Crm.Host -- db provision-roles

$env:ConnectionStrings__AliasMigrator = "$db;Username=alias_migrator;Password=$migrator"
dotnet run --project src/crm/Alias.Crm.Host -- db migrate

# The running host must not hold the deploy-time secrets.
Remove-Item env:ConnectionStrings__AliasAdmin, env:ConnectionStrings__AliasMigrator,
  env:AliasDatabase__MigratorPassword, env:AliasDatabase__AppPassword, env:AliasDatabase__AuditReaderPassword
```

### 2.4 Synthetic data

```powershell
$env:ConnectionStrings__AliasApp = "$db;Username=alias_app;Password=$app"
dotnet run --project tools/Alias.Seed
```

The seeder prints each synthetic user with a password, once. Note them. To use one password for all, set `ALIAS_SEED_PASSWORD` first (at least 12 characters with upper case, lower case, digit and symbol).

### 2.5 Web build and host

```powershell
pnpm install --frozen-lockfile
pnpm -r build
$env:Alias__WebApp__Path = (Resolve-Path web/apps/crm/dist).Path
$env:ASPNETCORE_URLS = 'https://localhost:7443'
$env:ASPNETCORE_ENVIRONMENT = 'Demo'
dotnet run --project src/crm/Alias.Crm.Host
```

Open `https://localhost:7443` and sign in with a seeded user. `GET /health/live` answers `Healthy`. Type `localhost`, not `127.0.0.1` (`AllowedHosts`). Without `Alias__WebApp__Path` the host serves the API only. The host reads the web build at start, so restart it after a new build. For the ERP sync with the mock adapter, see section 5.

### 2.6 Clean up

Stop the host with Ctrl+C, then remove the container you created:

```powershell
docker rm -f -v alias-dev-pg
```

### 2.7 Web only, without a database

```powershell
pnpm install --frozen-lockfile
pnpm --filter @alias/crm dev
```

Open `http://localhost:5173/fixtures/dev.html` (check the port that Vite prints). This page uses a fake server in the browser, with synthetic data. The dev server has no proxy to the real host.

### 2.8 Build, test and format

```powershell
dotnet build AliasBusinessSuite.slnx -c Release --no-restore
dotnet test --solution AliasBusinessSuite.slnx -c Release --no-build   # Microsoft Testing Platform (global.json "test.runner")
pnpm -r lint; pnpm -r typecheck; pnpm -r test; pnpm -r build
pnpm run format                                                         # Prettier (web workspace and root config)
dotnet format AliasBusinessSuite.slnx                                   # .NET formatting / code style
```

The integration tests start their own PostgreSQL containers (Testcontainers), so Docker must be running. Do not run two full test suites at the same time: on Windows this has exhausted local ports.

## 3. Run every gate (same as CI)

```powershell
pwsh scripts/ci.ps1        # PowerShell
bash scripts/ci.sh         # Git Bash or Linux; this is what .github/workflows/ci.yml runs
```

Without an argument, both scripts run all 21 gates in the same order (list: `scripts/gates.txt`). They print `PASS` / `FAIL` / `FAIL (NOT RUN)` per gate and a summary table, and exit non-zero if any gate did not pass. A gate is never skipped silently: if Docker is not running, the integration tests fail and every security gate is reported as `FAIL (NOT RUN)`. A run also fails if its gates are not exactly those of `scripts/gates.txt`; a new gate needs a line there.

**One group only:** `bash scripts/ci.sh checks` or `image` (same for `ci.ps1`). CI runs the two groups as parallel jobs. `image` holds the container scan and the end-to-end tests; `checks` holds the rest; `pnpm install` runs in both. The check that `main` requires, `deterministic gates`, is a third job. It passes only if both groups passed, so it is red when a job fails, is cancelled or is skipped.

| Gate | Command (inside the scripts) |
|---|---|
| toolchain versions | exact match: `node --version` = `.node-version`, `pnpm --version` = `packageManager`, `dotnet --version` = `global.json` `sdk.version` (a newer patch SDK selected by roll-forward fails the gate); minimum shared runtime: the highest installed 10.0.x `Microsoft.NETCore.App` and `Microsoft.AspNetCore.App` (what build/test roll forward to) must be >= 10.0.16 |
| exception expiry | `node scripts/check-exceptions.test.mjs` (fixture self-test of the checks below, plain node) then `node scripts/check-exceptions.mjs`: FAIL when an approved exception in `docs/exceptions.json` is past its expiry while its "still present" check matches, when the JSON and docs/REVIEW-GATES.md §5 disagree, or when a Trivy ignore mechanism is present (`.trivyignore*` / `.rego` files, `trivy.yaml` outside the licence allow-list, ignore/filter options or extra `TRIVY_*` settings in the CI scripts/workflows); WARN (printed after the summary table) within 14 days of an expiry or review date. `ALIAS_EXCEPTIONS_TODAY=YYYY-MM-DD` overrides the date for negative tests only (refused when `CI=true`) |
| dotnet restore --locked-mode | `dotnet restore AliasBusinessSuite.slnx --locked-mode` (NuGet lock files committed; NuGet audit warnings are errors) |
| dotnet format --verify-no-changes | `dotnet format AliasBusinessSuite.slnx --verify-no-changes --no-restore` |
| dotnet build -c Release | analyzers `latest-recommended`, warnings as errors, code style enforced in build |
| dotnet test -c Release | unit, architecture (ADR-0002 dependency rules) and host integration tests (Testcontainers, needs Docker) |
| pnpm install --frozen-lockfile | `minimumReleaseAge` (14 days) applies when the lockfile is re-resolved; `strictDepBuilds: true` fails on any dependency build script (allow-list empty) |
| web format:check / lint / typecheck / test / build | `prettier --check .`, `pnpm -r lint` (ESLint, `--max-warnings 0`), `pnpm -r typecheck` (TS strict), `pnpm -r test` (Vitest), `pnpm -r build` |
| gitleaks (history + working tree) | `scripts/gitleaks-scan.sh` in the gitleaks container: `git log --all` history, then all tracked and untracked non-ignored files. Suppressions are disabled: `--ignore-gitleaks-allow`, no `.gitleaksignore` loaded, and the gate fails if any `.gitleaks.toml` / `.gitleaks.yml` / `.gitleaksignore` exists |
| semgrep rule tests | `semgrep --test --strict` on `.semgrep/alias.yml` with fixtures `.semgrep/alias.cs` / `.semgrep/alias.tsx` |
| semgrep scan (registry packs) | `semgrep scan --strict --error --disable-nosem` with `p/csharp`, `p/typescript`, `p/react`, `p/secrets` via `scripts/semgrep-registry.py` (approved exception EX-02): records every loaded rule ID + SHA-256 in `artifacts/semgrep-rules.json` and fails if a rule of `.semgrep/registry-baseline.txt` disappeared from the packs |
| semgrep scan (ALIAS rules, nosem off) | `semgrep scan --strict --error --disable-nosem --config .semgrep/alias.yml` (offline; `nosemgrep` comments cannot silence ALIAS rules) |
| trivy vulnerabilities (HIGH,CRITICAL) | `trivy fs --scanners vuln --severity UNKNOWN,LOW,MEDIUM,HIGH,CRITICAL --include-dev-deps --ignorefile=` (lock files) → `artifacts/trivy-vuln.json`; all findings printed (unfiltered); then `node scripts/check-exceptions.mjs --trivy-gate artifacts/trivy-vuln.json` fails on every HIGH/CRITICAL finding except exact (id, purl) pairs declared in `trivyIgnore` of an approved, unexpired exception (listed as accepted), and on a report that misses a lock file. No Trivy ignore file |
| trivy licences | `trivy fs --scanners license --severity UNKNOWN,HIGH,CRITICAL --exit-code 1` with the policy in `trivy.yaml` |
| sbom (CycloneDX) | `trivy convert --format cyclonedx` → `artifacts/sbom.cdx.json` (git-ignored; uploaded as a CI artifact) |
| container scan (host image) | `node scripts/container-scan.test.mjs` (self-test of the evaluation), then `node scripts/container-scan.mjs`: builds target `host` of `deploy/crm-host.Dockerfile` from the working tree, exports that image by its id and scans the file with Trivy (vulnerabilities and secrets). Fails on every HIGH or CRITICAL, also without a fix, with **no exceptions**; on a failed build or scan; and on a report that is damaged, incomplete or about another image. Exit code 69 (no Docker) is `FAIL (NOT RUN)`. It removes its image and file and leaves only the build cache; after a killed run, look for `alias-container-scan` in `docker image ls`. Licences are not checked (docs/REVIEW-GATES.md §1) |
| e2e (Playwright, axe) | `node tests/e2e/run.mjs`: builds the image, starts a disposable stack (project `alias-crm-e2e`, never the demo), runs the suites in Chromium and the main path in Firefox and WebKit, removes the stack. No retries. Fails if one of the browsers ran no test. Axe: 0 serious or critical; "incomplete" results are not counted. It downloads the pinned browsers when they are missing; on Linux they also need system packages once: `pnpm --filter @alias/e2e exec playwright install-deps`. Exit code 69 (no Docker, no working browser) is reported as `FAIL (NOT RUN)` |

**Evidence of failed end-to-end tests.** On failure, CI uploads `tests/e2e/test-results/failures` and `host.log` for 3 days as `e2e-failures`. **While the repository is public, so is this artifact.** It can contain, for each failed test: screenshots, the page structure and texts, a trace with the actions, the test's source and file paths of the runner; and the log of the test host (SQL text without values, no e-mail address). If the stack does not start, there are no tests, and the log is that of all its containers; it also names the synthetic demo users (`…@demo.alias.example`). The console output of Playwright and `psql`, which is public too, shows `***` in place of the same secrets. The console shows which container failed and its last 60 lines. All data is synthetic. The upload happens only if `run.mjs` searched every file, also inside the traces, and found no secret of the stack (shared password, database passwords, certificate key, mock ERP values) and no session cookie or token of the host. If it finds one, it deletes the file, does not show the log in the console, and nothing is uploaded. Nothing is uploaded either after a killed run, or if the list of secrets could not be read.

**Browsers in CI.** The job `image` installs them in a step before its gates, for at most 20 minutes. If that step fails, the job goes on, so that the other gates still report; the gate `e2e` starts every browser itself and is `FAIL (NOT RUN)`, which makes the job red.

Docker details: the repository is mounted **read-only** (`/src:ro`); the NuGet global packages folder is mounted read-only so Trivy can read package licences; reports are written by redirecting container stdout into `artifacts/`. The Trivy vulnerability database is cached in the Docker volume `alias-trivy-cache` (delete it with `docker volume rm alias-trivy-cache` to force a fresh download); if `TRIVY_CACHE_DIR` is set, that host directory is used instead (CI does this so `actions/cache` can keep the DB between runs). Semgrep registry packs and the Trivy database are downloaded at run time (network required).

### C# coding note: no primary constructors

Do not use C# 12 primary constructors (`class Foo(IBar bar)`). The pinned Semgrep engine (1.185.0) cannot fully parse them, and the SAST gates run with `--strict`, so a partially parsed file fails the gate (and would otherwise be only partly scanned). `.editorconfig` sets `csharp_style_prefer_primary_constructors = false:silent` so the IDE does not suggest them. Revisit when the Semgrep image is upgraded.

## 4. Updating pinned versions

- NuGet: edit `Directory.Packages.props`, then `dotnet restore AliasBusinessSuite.slnx --force-evaluate` and commit the changed `packages.lock.json` files.
- npm: edit the `catalog:` in `pnpm-workspace.yaml`, run `pnpm install`, commit `pnpm-lock.yaml`.
- Scanner images: update tag **and** digest in `scripts/tool-images.env`.
- Semgrep registry baseline (after reviewing removed/modified rules reported by the gate): `docker run --rm -v "<repo>:/src:ro" -w /src <SEMGREP_IMAGE> python3 /src/scripts/semgrep-registry.py --print-baseline p/csharp p/typescript p/react p/secrets > .semgrep/registry-baseline.txt`, then commit it in a PR.
- GitHub Actions: update the full commit SHA and the `# vX.Y.Z` comment in `.github/workflows/ci.yml` (Dependabot proposes these).
- .NET SDK: `global.json` and `dotnet-version` in `.github/workflows/ci.yml` together; raise the runtime minimum in `scripts/ci.sh` and `scripts/ci.ps1` together when a runtime patch fixes an advisory. Node: `.node-version` and `engines`.
- Every change: version published at least two weeks earlier, licence checked against docs/DEPENDENCIES.md §5, entry updated in docs/DEPENDENCIES.md.

## 5. ERP sync with the mock adapter (development and demo, synthetic data)

**To show the product, use the ready-made demo: [DEMO.md](DEMO.md).** It sets up everything below by itself. The steps here are for running the host from source.

The mock adapter is the only adapter in M1. It serves fictitious customers and accepts any credential, so it runs only in the environments `Development`, `Test` and `Demo` (exact spelling) and only with the flag below. With the flag in any other environment, the host refuses to start.

1. Seed the database: `dotnet run --project tools/Alias.Seed` (needs `ConnectionStrings__AliasApp`; database `alias_dev_*` or `alias_demo_*`). It creates one connection per company, with a fixed id. Ids are not secrets.
2. Take the ids from this table:

   | Company | Connection id | Credential variable |
   |---|---|---|
   | Atlas Démo SARL | `019ad000-0000-7000-8000-00000000c71a` | `ALIAS_ERP_019AD00000007000800000000000C71A_CREDENTIAL` |
   | Oasis Démo SA | `019ad000-0000-7000-8000-00000000c45a` | `ALIAS_ERP_019AD00000007000800000000000C45A_CREDENTIAL` |

3. A connection may use only its own credential variable: `ALIAS_ERP_<connection id, 32 uppercase hex digits, no dashes>_CREDENTIAL`. `secret_reference` holds this name after `env:`. A run with any other reference fails before a value is read.
4. Set the variables in the shell that starts the host. The value is synthetic, at least 8 characters; never use a real ERP credential.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Demo'
$env:Connect__Adapters__Mock__Enabled = 'true'
$id = '<connection id from step 2>'
Set-Item "env:ALIAS_ERP_$($id.Replace('-', '').ToUpperInvariant())_CREDENTIAL" ([guid]::NewGuid().ToString('N'))
dotnet run --project src/crm/Alias.Crm.Host --no-launch-profile
```

A run starts only when a signed-in, authorised user calls `POST /api/v1/connect/sync-runs`; nothing is scheduled.

A database seeded before T06b has references that are no longer accepted, and one seeded before T09a has random ids. Seed a new database.

**Connection pool.** Each run started over HTTP uses two pooled connections: the request's transaction for the whole run, and the runner's own. The limits below keep sync runs from using up the pool. The host refuses to start unless `Maximum Pool Size` in `ConnectionStrings__AliasApp` is at least 2 × `MaxConcurrent` + 10 (the Npgsql default pool of 100 covers the defaults, which need 30).

| Setting | Default | Allowed |
|---|---|---|
| `Connect:SyncRuns:MaxConcurrent` | 10 starts in progress, whole host | above the company limit; see the pool rule |
| `Connect:SyncRuns:MaxConcurrentPerCompany` | 5 | at least 1, below `MaxConcurrent` |
| `Connect:SyncRuns:MaxDuration` | 5 minutes | 1 second to 1 hour |
| `Connect:Runtime:MaxRunDuration` | 80 % of `MaxDuration` | shorter than `MaxDuration` |

The limits apply per host process. What a client sees when something is short:

| Situation | Answer |
|---|---|
| A limit is reached | 503 `sync-unavailable` with `Retry-After`, at once; nothing is stored. The answer does not say which limit |
| No connection for the run itself, before it starts | 503 `sync-unavailable` after the pool `Timeout`; no run |
| No connection for the request (sign-in check or its own transaction) | 500 `internal-error` after the pool `Timeout`; no run |
| No connection while a page is applied | 201, run `failed`, summary `database-unavailable: …` |
| The end of a run cannot be recorded after 3 attempts | 201, run still `running`. The next start answers 409 until the lease expires (5 minutes by default), then marks the run interrupted |

`errorSummary` holds only text written by the runtime. The detail of database, ERP adapter and unexpected errors is in the server log (event 6007), with the credential redacted.
