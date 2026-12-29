#!/usr/bin/env bash
# ALIAS local CI — the deterministic gates of docs/REVIEW-GATES.md §1, identical to scripts/ci.ps1 and
# to .github/workflows/ci.yml (which runs this script).
# Usage: bash scripts/ci.sh        every gate. Exit code 0 only if every gate PASSes.
#        bash scripts/ci.sh checks | image     one group of scripts/gates.txt (the two parallel jobs of ci.yml)
# A gate that cannot run (missing tool, Docker unavailable, failed prerequisite) is FAIL (NOT RUN).
set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT" || exit 2
GROUP="${1:-all}"
case "$#:$GROUP" in 0:all | 1:all | 1:checks | 1:image) ;; *) echo "usage: bash scripts/ci.sh [all|checks|image]" >&2; exit 2 ;; esac

export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
export TESTINGPLATFORM_TELEMETRY_OPTOUT=1
# Git Bash: do not rewrite container paths such as /src into Windows paths.
export MSYS_NO_PATHCONV=1

SOLUTION="AliasBusinessSuite.slnx"
ARTIFACTS="$ROOT/artifacts"
TRIVY_CACHE_VOLUME="alias-trivy-cache"
# No Trivy ignore file: every Trivy run passes --ignorefile= (ignore files disabled), so the scan, the table and
# the SBOM show every finding. HIGH/CRITICAL findings are accepted only by approved exceptions declared in
# docs/exceptions.json (trivyIgnore), evaluated by scripts/check-exceptions.mjs --trivy-gate (docs/REVIEW-GATES.md §5).
# Public registry packs float (approved exception EX-02): their rule inventory is recorded and checked against
# .semgrep/registry-baseline.txt by scripts/semgrep-registry.py. The ALIAS rules are pinned in-repo and run separately.
SEMGREP_REGISTRY_PACKS=(p/csharp p/typescript p/react p/secrets)
# Minimum shared .NET runtime patch (Microsoft.NETCore.App and Microsoft.AspNetCore.App): 10.0.16 fixes 8 HIGH
# advisories of 10.0.15 (docs/DEPENDENCIES.md §7.14). Same value in ci.ps1.
DOTNET_RUNTIME_MIN="10.0.16"

image() { grep -E "^$1=" "$ROOT/scripts/tool-images.env" | head -n 1 | cut -d= -f2- | tr -d '\r'; }
GITLEAKS_IMAGE="$(image GITLEAKS_IMAGE)"
SEMGREP_IMAGE="$(image SEMGREP_IMAGE)"
TRIVY_IMAGE="$(image TRIVY_IMAGE)"

# Docker on Windows (Git Bash) needs D:/... style host paths.
host_path() { if command -v cygpath >/dev/null 2>&1; then cygpath -m "$1"; else printf '%s' "$1"; fi; }
ROOT_MOUNT="$(host_path "$ROOT")"
NUGET_DIR="${NUGET_PACKAGES:-$HOME/.nuget/packages}"

# ---------------------------------------------------------------------------------------------- gates
GATE_NAMES=()
GATE_RESULTS=()
GATE_SECONDS=()

record() { GATE_NAMES+=("$1"); GATE_RESULTS+=("$2"); GATE_SECONDS+=("$3"); }

gate() {
  local name="$1"; shift
  printf '\n==> %s\n' "$name"
  local start=$SECONDS rc=0 result
  "$@" || rc=$?
  case $rc in
    0) result="PASS" ;;
    69) result="FAIL (NOT RUN)" ;; # the gate itself reports that it could not run (EX_UNAVAILABLE)
    *) result="FAIL" ;;
  esac
  record "$name" "$result" $((SECONDS - start)); printf -- '--- %s: %s\n' "$result" "$name"
}

not_run() {
  printf '\n==> %s\n--- FAIL (NOT RUN): %s — %s\n' "$1" "$1" "$2"
  record "$1" "FAIL (NOT RUN)" 0
}

passed() {
  local i
  for i in "${!GATE_NAMES[@]}"; do
    [ "${GATE_NAMES[$i]}" = "$1" ] && [ "${GATE_RESULTS[$i]}" = "PASS" ] && return 0
  done
  return 1
}

# Is this group part of the run?
wants() { [ "$GROUP" = all ] || [ "$GROUP" = "$1" ]; }

# The names of scripts/gates.txt for this run. Fails on a line without a known group: no job would run that gate.
expected_gates() {
  awk -F'|' -v group="$GROUP" '
    { sub(/\r$/, "") } /^#/ { next }
    NF != 2 || $2 == "" || $1 !~ /^(checks|image|both)$/ { bad = 1; next }
    group == "all" || $1 == "both" || $1 == group { print $2; n++ }
    END { exit (bad || !n) }' scripts/gates.txt
}

have() { command -v "$1" >/dev/null 2>&1; }

# ------------------------------------------------------------------------------------- gate bodies
toolchain() {
  local rc=0 want have_v
  want="$(tr -d '\r\n ' < .node-version)"
  have_v="$(node --version 2>/dev/null | sed 's/^v//')"
  echo "node   required $want, found ${have_v:-none}"; [ "$have_v" = "$want" ] || rc=1
  want="$(node -p "require('./package.json').packageManager.split('@')[1]" 2>/dev/null)"
  have_v="$(pnpm --version 2>/dev/null)"
  echo "pnpm   required ${want:-?}, found ${have_v:-none}"; [ -n "$want" ] && [ "$have_v" = "$want" ] || rc=1
  # Exact SDK pin from global.json (stricter than its latestPatch roll-forward, so local and CI match).
  want="$(node -p "require('./global.json').sdk.version" 2>/dev/null)"
  have_v="$(dotnet --version 2>/dev/null)" || have_v=""
  echo "dotnet required ${want:-?}, found ${have_v:-none}"; [ -n "$want" ] && [ "$have_v" = "$want" ] || rc=1
  # Shared runtimes: build/test hosts roll forward to the highest installed patch of the same major.minor,
  # which must be at least DOTNET_RUNTIME_MIN (docs/DEPENDENCIES.md §7.6, T02 review S-02).
  local fw runtimes line="${DOTNET_RUNTIME_MIN%.*}" min_patch="${DOTNET_RUNTIME_MIN##*.}"
  runtimes="$(dotnet --list-runtimes 2>/dev/null)" || runtimes=""
  for fw in Microsoft.NETCore.App Microsoft.AspNetCore.App; do
    have_v="$(printf '%s\n' "$runtimes" | awk -v fw="$fw" -v line="$line." '
      $1 == fw && index($2, line) == 1 && $2 ~ /^[0-9]+\.[0-9]+\.[0-9]+$/ {
        split($2, v, "."); if (best == "" || v[3] + 0 > max) { max = v[3] + 0; best = $2 } }
      END { print best }')"
    echo "runtime $fw required >= $DOTNET_RUNTIME_MIN (highest $line.x), found ${have_v:-none}"
    [ -n "$have_v" ] && [ "${have_v##*.}" -ge "$min_patch" ] || rc=1
  done
  return $rc
}

gitleaks_scan() {
  docker run --rm --network none -v "$ROOT_MOUNT:/src:ro" --entrypoint sh "$GITLEAKS_IMAGE" /src/scripts/gitleaks-scan.sh
}

semgrep_rule_tests() {
  # semgrep --test needs the rules and fixtures in a non-hidden directory; copy them inside the container.
  docker run --rm --network none -v "$ROOT_MOUNT:/src:ro" "$SEMGREP_IMAGE" sh -c \
    'mkdir -p /tmp/rules && cp /src/.semgrep/alias.* /tmp/rules/ && cd /tmp/rules && semgrep --test --strict --metrics=off --disable-version-check .'
}

semgrep_scan_registry() {
  # One container: download + hash the packs, compare with the baseline, run the scan (--strict --error,
  # default nosemgrep handling for registry rules). Inventory JSON -> artifacts/semgrep-rules.json; log on stderr.
  docker run --rm -v "$ROOT_MOUNT:/src:ro" -w /src "$SEMGREP_IMAGE" \
    python3 /src/scripts/semgrep-registry.py --baseline /src/.semgrep/registry-baseline.txt \
    "${SEMGREP_REGISTRY_PACKS[@]}" > "$ARTIFACTS/semgrep-rules.json"
}

semgrep_scan_alias() {
  # ALIAS rules cannot be silenced with "nosemgrep" comments (review finding S-02); runs offline.
  docker run --rm --network none -v "$ROOT_MOUNT:/src:ro" -w /src "$SEMGREP_IMAGE" \
    semgrep scan --metrics=off --disable-version-check --strict --error --disable-nosem --config .semgrep/alias.yml .
}

# Common Trivy invocation. /src/.git is masked by an empty tmpfs: Trivy does not need git metadata and
# its git "dirty" check is very slow on Windows bind mounts. bin/ and obj/ are derived build output whose
# packages come from the scanned lock files; node_modules stays visible because licences are read there.
# The vulnerability DB cache is the Docker volume alias-trivy-cache, or the host directory TRIVY_CACHE_DIR
# when set (CI caches that directory between runs; the container then runs as the calling user so the
# cached files stay readable by the runner).
trivy_cache_args() {
  if [ -n "${TRIVY_CACHE_DIR:-}" ]; then
    mkdir -p "$TRIVY_CACHE_DIR"
    printf '%s\n' -v "$(host_path "$TRIVY_CACHE_DIR"):/cache"
    if [ "$(uname -s)" = "Linux" ]; then printf '%s\n' --user "$(id -u):$(id -g)"; fi
  else
    printf '%s\n' -v "$TRIVY_CACHE_VOLUME:/cache"
  fi
}

trivy() {
  local cache_args=()
  mapfile -t cache_args < <(trivy_cache_args)
  docker run --rm -v "$ROOT_MOUNT:/src:ro" --mount type=tmpfs,destination=/src/.git \
    -v "$(host_path "$NUGET_DIR"):/nuget:ro" -e NUGET_PACKAGES=/nuget \
    "${cache_args[@]}" "$TRIVY_IMAGE" "$@"
}
TRIVY_FS=(fs --cache-dir /cache --disable-telemetry --skip-version-check --config /src/trivy.yaml
  --include-dev-deps --skip-dirs '**/bin' --skip-dirs '**/obj' --skip-dirs artifacts --skip-dirs .claude/worktrees --quiet
  --ignorefile=)
# Report conversion runs offline (no network: no telemetry or version checks; convert has no flags for them).
trivy_convert() {
  docker run --rm --network none -v "$ARTIFACTS_MOUNT:/artifacts:ro" "$TRIVY_IMAGE" convert --quiet --ignorefile= "$@"
}

trivy_vulnerabilities() {
  [ -d "$NUGET_DIR" ] || { echo "NuGet packages folder not found: $NUGET_DIR (run dotnet restore first)"; return 1; }
  trivy "${TRIVY_FS[@]}" --scanners vuln --severity UNKNOWN,LOW,MEDIUM,HIGH,CRITICAL --format json --list-all-pkgs /src > "$ARTIFACTS/trivy-vuln.json" || return 1
  echo "-- all findings (information, unfiltered; only HIGH and CRITICAL fail the gate)"
  trivy_convert --format table /artifacts/trivy-vuln.json || return 1
  echo "-- gate: HIGH,CRITICAL (accepted only if declared by an approved exception: docs/exceptions.json trivyIgnore)"
  node scripts/check-exceptions.mjs --trivy-gate artifacts/trivy-vuln.json
}

trivy_licenses() {
  [ -d "$NUGET_DIR" ] || { echo "NuGet packages folder not found: $NUGET_DIR (run dotnet restore first)"; return 1; }
  # trivy.yaml classifies licences; CRITICAL = denied (AGPL, GPL, SSPL, Commons Clause, non-commercial),
  # HIGH = restricted, UNKNOWN = not on the allow-list. Any of them fails the gate.
  trivy "${TRIVY_FS[@]}" --scanners license --severity UNKNOWN,HIGH,CRITICAL --exit-code 1 --format table /src
}

sbom() {
  [ -s "$ARTIFACTS/trivy-vuln.json" ] || { echo "missing $ARTIFACTS/trivy-vuln.json"; return 1; }
  trivy_convert --format cyclonedx /artifacts/trivy-vuln.json > "$ARTIFACTS/sbom.cdx.json" || return 1
  node -e '
    const bom = JSON.parse(require("fs").readFileSync(process.argv[1], "utf8"));
    const n = (bom.components || []).length;
    console.log(`CycloneDX ${bom.specVersion}: ${n} components -> artifacts/sbom.cdx.json`);
    process.exit(bom.bomFormat === "CycloneDX" && n > 0 ? 0 : 1);' artifacts/sbom.cdx.json
}

# ------------------------------------------------------------------------------------------- run
mkdir -p "$ARTIFACTS"
ARTIFACTS_MOUNT="$(host_path "$ARTIFACTS")"
: > "$ARTIFACTS/exceptions-warnings.txt"   # rewritten by the exception-expiry gate

echo "ALIAS CI (bash) — $(date -u +%Y-%m-%dT%H:%M:%SZ) — $ROOT — gates: $GROUP"

if wants checks; then
if have node && have pnpm && have dotnet; then gate "toolchain versions" toolchain
else not_run "toolchain versions" "node, pnpm or dotnet not on PATH"; fi

# Approved exceptions (docs/exceptions.json): fail after expiry while the issue is still present.
# The self-test (fixtures, plain node) runs first: the exception checks and the Trivy evaluator must work.
exception_expiry() { node scripts/check-exceptions.test.mjs && node scripts/check-exceptions.mjs; }
if have node; then gate "exception expiry" exception_expiry
else not_run "exception expiry" "node not on PATH"; fi

# .NET
if have dotnet; then
  gate "dotnet restore --locked-mode" dotnet restore "$SOLUTION" --locked-mode
else
  not_run "dotnet restore --locked-mode" "dotnet not on PATH"
fi
if passed "dotnet restore --locked-mode"; then
  gate "dotnet format --verify-no-changes" dotnet format "$SOLUTION" --verify-no-changes --no-restore
  gate "dotnet build -c Release" dotnet build "$SOLUTION" -c Release --no-restore
else
  not_run "dotnet format --verify-no-changes" "restore failed or not run"
  not_run "dotnet build -c Release" "restore failed or not run"
fi
if passed "dotnet build -c Release"; then
  gate "dotnet test -c Release" dotnet test --solution "$SOLUTION" -c Release --no-build
else
  not_run "dotnet test -c Release" "build failed or not run"
fi
fi

# Web
if have pnpm; then
  gate "pnpm install --frozen-lockfile" pnpm install --frozen-lockfile
else
  not_run "pnpm install --frozen-lockfile" "pnpm not on PATH"
fi
if wants checks; then
for step in "format:check|pnpm run format:check" "lint|pnpm -r lint" "typecheck|pnpm -r typecheck" \
            "test|pnpm -r test" "build|pnpm -r build"; do
  label="web ${step%%|*}"; cmd="${step#*|}"
  if passed "pnpm install --frozen-lockfile"; then
    # shellcheck disable=SC2086 # cmd is a fixed, word-split command line from the list above
    gate "$label" $cmd
  else
    not_run "$label" "pnpm install failed or not run"
  fi
done

# Security (pinned Docker images, repository mounted read-only)
if have docker && docker info >/dev/null 2>&1; then
  gate "gitleaks (history + working tree)" gitleaks_scan
  gate "semgrep rule tests" semgrep_rule_tests
  gate "semgrep scan (registry packs)" semgrep_scan_registry
  gate "semgrep scan (ALIAS rules, nosem off)" semgrep_scan_alias
  gate "trivy vulnerabilities (HIGH,CRITICAL)" trivy_vulnerabilities
  gate "trivy licences" trivy_licenses
  gate "sbom (CycloneDX)" sbom
else
  for g in "gitleaks (history + working tree)" "semgrep rule tests" "semgrep scan (registry packs)" \
           "semgrep scan (ALIAS rules, nosem off)" "trivy vulnerabilities (HIGH,CRITICAL)" \
           "trivy licences" "sbom (CycloneDX)"; do
    not_run "$g" "Docker engine unavailable"
  done
fi
fi

if wants image; then
# The shipped image: built from this tree and scanned, no exceptions. The self-test proves that the evaluation can fail.
container_scan() { node scripts/container-scan.test.mjs && node scripts/container-scan.mjs; }
if ! have node; then not_run "container scan (host image)" "node not on PATH"
elif ! have docker || ! docker info >/dev/null 2>&1; then not_run "container scan (host image)" "Docker engine unavailable"
else gate "container scan (host image)" container_scan; fi

# End to end: Playwright against the delivered image, in a disposable stack (tests/e2e/run.mjs). Last, because it is the
# longest. The script exits with 69 when Docker or a browser is missing. No retries.
if ! passed "pnpm install --frozen-lockfile"; then not_run "e2e (Playwright, axe)" "pnpm install failed or not run"
elif ! have docker || ! docker info >/dev/null 2>&1; then not_run "e2e (Playwright, axe)" "Docker engine unavailable"
else gate "e2e (Playwright, axe)" node tests/e2e/run.mjs; fi
fi

# ----------------------------------------------------------------------------------------- summary
failed=0
printf '\n%-42s %-16s %s\n' "GATE" "RESULT" "SECONDS"
printf '%s\n' "------------------------------------------------------------------------"
for i in "${!GATE_NAMES[@]}"; do
  printf '%-42s %-16s %s\n' "${GATE_NAMES[$i]}" "${GATE_RESULTS[$i]}" "${GATE_SECONDS[$i]}"
  [ "${GATE_RESULTS[$i]}" = "PASS" ] || failed=$((failed + 1))
done
printf '%s\n' "------------------------------------------------------------------------"
if [ -s "$ARTIFACTS/exceptions-warnings.txt" ]; then
  echo "WARNINGS (exception expiry):"
  cat "$ARTIFACTS/exceptions-warnings.txt"
fi
if ! expected="$(expected_gates)" || [ "$expected" != "$(printf '%s\n' "${GATE_NAMES[@]}")" ]; then
  echo "CI RESULT: FAIL (the gates above are not those of scripts/gates.txt for '$GROUP')"
  exit 1
fi
if [ "$failed" -eq 0 ]; then
  echo "CI RESULT: PASS (${#GATE_NAMES[@]} gates)"
  # The last job of ci.yml wants this value from each job, so a job that ran another group does not count.
  if [ -n "${GITHUB_OUTPUT:-}" ]; then echo "passed=$GROUP" >> "$GITHUB_OUTPUT"; fi
  exit 0
fi
echo "CI RESULT: FAIL ($failed of ${#GATE_NAMES[@]} gates not passed)"
exit 1
