# T10 handover

Branch `m1/10-gate2`. The lead adds the other sections.

## Container scan gate

Closes SEC-G2-1 and SEC-G2-8 of review gate 2.

**What.** Gate 21, `container scan (host image)`, in `ci.sh` and `ci.ps1`. It builds target `host` of `deploy/crm-host.Dockerfile` from the checked-out tree and scans it with the pinned Trivy 0.76.2 for vulnerabilities and secrets. Every HIGH or CRITICAL fails, also without a fix. There are no exceptions.

**How** (`scripts/container-scan.mjs`, called by both scripts):
- The image is used by the id that the build returns. It also gets a random tag of its own, only for a safe clean-up: an identical image can belong to the demo, and removing by id could delete the demo's tag.
- Trivy reads a file made by `docker save`. It gets neither the Docker socket nor the repository.
- The report must have the same layers as the built image and must list the packages of Ubuntu, .NET, ASP.NET Core and the host. Otherwise the gate fails.
- `scripts/check-exceptions.mjs` now also refuses ignore options in this script. To allow this, its check of `--ignorefile=` accepts the empty option as a quoted list element (`"--ignorefile=",`).
- `ci.yml` lists changes of `pnpm-lock.yaml` and `packages.lock.json` for the reviewer (SEC-G2-8).

**Results on 2026-12-29** (Windows, Docker 29.9.3):

| Check | Result |
|---|---|
| Current image | PASS: 0 CRITICAL, 0 HIGH, 27 MEDIUM, 0 secrets; 91 s, then 56 s with the build cache |
| Gate in `ci.sh` and `ci.ps1`, started at the same time (`pnpm install` and e2e replaced by stubs) | PASS in both; images and volumes unchanged afterwards |
| Scan part on the old base image `aspnet:10.0.15` | FAIL: the 9 HIGH are listed |
| The same report, cut in half | FAIL: not valid JSON |
| Image with a made-up GitHub token | FAIL: CRITICAL secret; the token is not shown |
| Failed build; Trivy image that does not exist | FAIL |
| Docker not reachable | exit code 69, NOT RUN |
| Self-tests | container scan 25 of 25; exceptions 83 of 83 |

**Limits**
- Licences are not checked. The Ubuntu packages under GPL and LGPL wait for an owner decision.
- The libraries inside the built web files cannot be recognised in the image. The gate `trivy vulnerabilities` checks them through `pnpm-lock.yaml`.
- Ubuntu's own severity can be lower than that of other sources.
- A killed run can leave its image and a folder `alias-container-scan-*` in the temporary directory.
- The demo-tools and PostgreSQL images are not scanned.

## CI in two parallel jobs

**Why.** On #37 CI took 29 minutes. The Ubuntu packages for the browsers took 14 of them (222 MB at 265 kB/s), the gates 13 min 37 s, of which e2e 5 min 12 s. The run on `main` after the merge (52579232981) was stopped at the 40-minute limit, still in that installation: **no gate ran on `main` for 58b6c22.**

**What.**
- `checks` (19 gates) and `image` (container scan, e2e) run in parallel; `pnpm install` runs in both. Together: all 21 gates.
- A third job has the required name `deterministic gates`. It runs always and passes only if both jobs report `success` and the group they ran. Without "always", GitHub would skip it after a failure and count it as passed.
- `scripts/gates.txt` gives every gate its group. The scripts fail if the gates that ran differ from it, or if a gate has no known group.
- Installing the browsers may take 20 minutes. After that the job goes on, and e2e is NOT RUN, so CI is red.
- Same pinned actions, read-only token and upload rules as before. The final job has no permissions and no checkout.

**Expected time.** `checks`: about 10 minutes. `image`: about 8 to 10 with a normal mirror, about 22 with the mirror as slow as on #37. The total is the longer of the two, plus the final job. These are estimates from the times of #37. Two jobs use a few more runner minutes in total.

**No browser cache.** The browsers download in 7 seconds, so a cache would not help. It would be safe: GitHub keeps a cache written by a pull request, also from a fork, in the scope of that pull request, and `main` cannot read it.

**Checks** (the scripts with stubs in place of the tools, no real gates):

| Check | Result |
|---|---|
| No argument, `checks`, `image`, in both scripts | 21, 19 and 3 gates |
| A gate fails | exit code 1, the job reports no passed group |
| A gate removed from the script; a gate with an unknown group | FAIL |
| Final job: 256 combinations of results and groups | passes only for `success checks` with `success image` |

**Not tested:** the workflow on GitHub; the pull request will show it. `actionlint` is not installed; the YAML was parsed.

**Open point.** Caching the Ubuntu packages would remove the slow part when the mirror is slow. It is not done: it adds a cache of system packages that needs a security review.
