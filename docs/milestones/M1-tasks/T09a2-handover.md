# M1 · T09a step 2 handover — image and demo package

- Date: 2026-12-26 · Branch: `m1/09a-demo-package`, on top of T09a step 1. Agent: `devops`.
- Synthetic data only. No migration, no new NuGet or npm package, no change to a CI gate, nothing changed in `web/` or `src/`.
- Runbook for the owner: [DEMO.md](../../runbooks/DEMO.md).

## Open points for the lead
1. **gitleaks fails on this branch until its history is rewritten.** Commit `d4cd9e3` contains a constant with the characters allowed in the demo password. The rule `generic-api-key` reports it. It is not a secret. The file is fixed at the branch tip, but the gate scans the history, and amend and rebase were not allowed in this task. The branch was never pushed: squash it or reword from that commit before the first push.
2. **9 HIGH vulnerabilities in the image** (below). The fix is ready but too young for the two-week rule until 2026-12-29.
3. **The licence policy refuses the base image's Ubuntu packages** (below). An owner decision before an image goes to a customer.

## What was built
| Part | Where |
|---|---|
| Image, targets `host` and `demo-tools` | `deploy/crm-host.Dockerfile`, `.dockerignore` (deny everything, then a short list) |
| Demo stack | `deploy/compose.demo.yml` |
| Commands: start, stop, status, password, sync, audit, certificate, reset | `deploy/demo.ps1` (Windows PowerShell 5.1 and 7), `deploy/demo.sh` |
| Secrets generator, seeding step, sync and audit steps | `tools/Alias.DemoSetup` (never in the product image) |
| Container health check | `tools/Alias.HealthProbe` (in the product image, which has no shell or curl) |

- **Secrets** are generated in a Docker volume, not in the repository folder. A folder on Windows cannot give one container account sole access; a volume can. Files are 0400 for account 1654; the database password is 0440. Each container mounts only its own files.
- **Settings** reach the host as `appsettings.Demo.json`, mounted from that volume. No password is in an environment variable, except the two mock ERP values: the host reads those only from the environment. They are synthetic, new at each start, and visible in `docker inspect`.
- **Certificate:** ECDSA P-256, name `localhost` only, not a certificate authority, one year, renewed in its last 30 days. The health check and the scenario steps verify it.
- **Containers:** non-root, read-only file system, no capabilities, no new privileges, memory and process limits, `restart: "no"`. The database network is internal. Only the host publishes a port: `127.0.0.1:5443` (`ALIAS_DEMO_PORT`).
- **`sync` and `audit`** were added because M1 §8 needs both and neither has a screen. They use the public API with a demo user.

## Results
Windows 11, Docker 29.9.3, Compose 5.7.1. The final run used a clean `git clone` of `e0f67ce` and a build without cache. After it, one constant was renamed (open point 1) and this file and a runbook line were written; the images were not built again.

| Check | Result |
|---|---|
| Build without cache, both images | 2 min 11 s. **Base images were already downloaded**, so a real first start takes longer |
| Start from nothing after the build | 17 s. Total 2 min 28 s |
| Image | 253 MB unpacked, 77 MB compressed; account 1654:1654 |
| ICU | Works in the container: a code sent decomposed (7 characters) was stored composed (6), and the same code composed got 409. `InvariantGlobalization` is not set |
| Files in all layers | no map, pdb, `.env`, key, seeder, demo tool or test file |
| Write attempt as the host account, **without** the read-only setting | refused for every folder and all 37 files. The first version failed this check: `WORKDIR` had given the application folder to the host account. Fixed in `2f945b4` |
| Scenario through the API, certificate verified | sign-in 204, lists 42 and 2, create 201, sync 12 created then 0, other company 403, read-only create 403, audit events present, sign-out 204, then 401 |
| Browser sign-in and list | Chromium, Firefox and WebKit: 25 rows, no page error. All three refuse the certificate unless told to continue |
| `localhost` with a port on `127.0.0.1` only | works in curl, Node.js and the three browsers; first page in 0.2 to 0.6 s |
| Stop, then start again | 24 s; the created account and the synced accounts are still there |
| Other interfaces | 3 other addresses of this PC: no connection. The listener is on 127.0.0.1 only |
| Port already in use | start fails with a clear message, everything is stopped, exit code 1 |
| Another port | 5444 works |
| Reset | another answer than `RESET` deletes nothing. `RESET` removed the demo's 2 volumes and the exported certificate; the other 47 volumes stayed |
| Secrets in container logs, start and build output, image history | 0 of 8 values found |
| Secrets in `docker inspect` | 0 of 6; the 2 mock ERP values are visible, as described |
| Unit tests of the generator | 5 passed, 1 skipped on Windows (file modes; must run on Linux CI). The modes were checked in the volume |
| Architecture tests, locked restore, Release build, format | 19 passed; exit 0; 0 warnings; exit 0 |
| Semgrep: C#, secrets, Dockerfile, compose and ALIAS rules on the new files | 0 findings |
| gitleaks | **1 finding on this branch**, see open point 1. The current files are clean |

Everything was stopped and removed after the checks, including the built images. The Docker build cache was left, because other projects share it.

## Trivy (0.76.2, repository policy, no exception added)
| Image | CRITICAL | HIGH | MEDIUM | LOW | Secrets |
|---|---|---|---|---|---|
| `alias-crm-host` | 0 | **9** | 48 | 1 | 0 |
| `alias-crm-demo-tools` (demo only) | 0 | 9 | 48 | 1 | 0 |
| `postgres:18.6-alpine3.24` (demo and tests) | **1** | **70** | 64 | 20 | 0 |

- **Host image:** no finding in ALIAS code or its packages. HIGH in the .NET runtime 10.0.15: CVE-2026-128145, -133284, -133285, -133289, -133290, -133298, -136568, -136570. HIGH in glibc: CVE-2026-136270.
- **Fix:** `aspnet:10.0.16-noble-chiseled-extra@sha256:d423e62cc92855b5bfcd0ddde7d03d11731d5e689ec82f7e93a1756302a400a8` has 0 HIGH and 27 MEDIUM. .NET 10.0.16 was released on 2026-12-08, but this image was built on 2026-12-15. I scanned it and did not run the demo on it.
- **This is not only the image:** the development PC and CI accept runtime 10.0.15 (`DOTNET_RUNTIME_MIN`), which has the same 8 advisories. The existing gate reads lock files and cannot see them.
- **PostgreSQL image:** the CRITICAL and 29 of the HIGH are in `gosu`, which does not run here because the container starts as the database account. The others are in system libraries. Changing the digest also changes the integration tests, so I left it.
- **Licences:** GPL or LGPL in `base-files`, `ca-certificates`, `gcc-14-base`, `libc6`, `libicu74`, `libssl3t64`, and unknown licences in `tzdata`. These are normal parts of a Linux base image, but `trivy.yaml` refuses them.

## Not checked
- Linux and macOS as the computer that runs the demo, Safari, and ARM processors. The scripts ran in Git Bash and Windows PowerShell 5.1, not in PowerShell 7.
- A first start that downloads the base images. The disk space in the runbook (5 GB) is an estimate.
- Access from another computer: tested only from this PC, against its other addresses.
- The optional trust step: the certificate export and its name were checked, the import into Windows was not run.
- The runbook scenario by hand in the interface, including Arabic.
- The full .NET suite, as instructed.

## Proposals
1. **CI gate `container image`:** build the image, scan it with the pinned Trivy, fail on HIGH and CRITICAL, repeat the write attempt and the ICU check. It should start after open points 2 and 3, or it is red from the first day.
2. Move the base image, `DOTNET_RUNTIME_MIN` and the SDK to 10.0.16 / 10.0.405 together on or after 2026-12-29.
3. A newer PostgreSQL image for the tests and the demo together.
4. Let the host read an ERP credential from a file. Then no secret is left in the environment (needs a decision on ADR-0014 and T06b).
5. The host should refuse to start without ICU, so that a wrong base image cannot store un-normalised codes.
6. Add the Docker ecosystem to Dependabot with the same 14-day delay.
