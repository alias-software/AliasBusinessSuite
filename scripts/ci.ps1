#Requires -Version 7.4
<#
.SYNOPSIS
  ALIAS local CI - the deterministic gates of docs/REVIEW-GATES.md section 1, identical to scripts/ci.sh
  (which .github/workflows/ci.yml runs).
.DESCRIPTION
  Usage: pwsh scripts/ci.ps1        every gate. Exit code 0 only if every gate PASSes.
         pwsh scripts/ci.ps1 checks | image     one group of scripts/gates.txt (the two parallel jobs of ci.yml)
  A gate that cannot run (missing tool, Docker unavailable, failed prerequisite) is FAIL (NOT RUN).
#>
[CmdletBinding()]
param([ValidateSet('all', 'checks', 'image')][string]$Group = 'all')

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# Native commands with a non-zero exit code throw, so a gate fails on the first failing command.
$PSNativeCommandUseErrorActionPreference = $true
# Decode native tool output (JSON reports, SBOM) as UTF-8 regardless of the console code page.
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)

$Root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Set-Location $Root

$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:TESTINGPLATFORM_TELEMETRY_OPTOUT = '1'

$Solution = 'AliasBusinessSuite.slnx'
$Artifacts = Join-Path $Root 'artifacts'
$TrivyCacheVolume = 'alias-trivy-cache'
# No Trivy ignore file: every Trivy run passes --ignorefile= (ignore files disabled), so the scan, the table and
# the SBOM show every finding. HIGH/CRITICAL findings are accepted only by approved exceptions declared in
# docs/exceptions.json (trivyIgnore), evaluated by scripts/check-exceptions.mjs --trivy-gate (REVIEW-GATES section 5).
# Public registry packs float (approved exception EX-02): their rule inventory is recorded and checked against
# .semgrep/registry-baseline.txt by scripts/semgrep-registry.py. The ALIAS rules are pinned in-repo and run separately.
$SemgrepRegistryPacks = @('p/csharp', 'p/typescript', 'p/react', 'p/secrets')
# Minimum shared .NET runtime patch (Microsoft.NETCore.App and Microsoft.AspNetCore.App): 10.0.16 fixes 8 HIGH
# advisories of 10.0.15 (docs/DEPENDENCIES.md section 7.14). Same value in ci.sh.
$DotnetRuntimeMin = [version]'10.0.16'

function Get-ToolImage([string]$Key) {
    $line = Get-Content (Join-Path $Root 'scripts/tool-images.env') | Where-Object { $_ -match "^$Key=" } | Select-Object -First 1
    if (-not $line) { throw "image $Key not found in scripts/tool-images.env" }
    return $line.Substring($Key.Length + 1).Trim()
}
$GitleaksImage = Get-ToolImage 'GITLEAKS_IMAGE'
$SemgrepImage = Get-ToolImage 'SEMGREP_IMAGE'
$TrivyImage = Get-ToolImage 'TRIVY_IMAGE'

# Docker accepts D:/... style host paths.
function ConvertTo-HostPath([string]$Path) { return ($Path -replace '\\', '/') }
$RootMount = ConvertTo-HostPath $Root
$NuGetDir = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget/packages' }

# ---------------------------------------------------------------------------------------------- gates
$Gates = [System.Collections.Generic.List[object]]::new()

function Invoke-Gate([string]$Name, [scriptblock]$Body) {
    Write-Host "`n==> $Name"
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    $result = 'PASS'
    try {
        & $Body
    }
    catch {
        Write-Host $_.Exception.Message
        # The gate itself reports that it could not run (EX_UNAVAILABLE, same rule as ci.sh).
        $notRun = $_.Exception -is [System.Management.Automation.NativeCommandExitException] -and $_.Exception.ExitCode -eq 69
        $result = if ($notRun) { 'FAIL (NOT RUN)' } else { 'FAIL' }
    }
    $Gates.Add([pscustomobject]@{ Gate = $Name; Result = $result; Seconds = [int]$watch.Elapsed.TotalSeconds })
    Write-Host "--- ${result}: $Name"
}

function Skip-Gate([string]$Name, [string]$Reason) {
    Write-Host "`n==> $Name`n--- FAIL (NOT RUN): $Name - $Reason"
    $Gates.Add([pscustomobject]@{ Gate = $Name; Result = 'FAIL (NOT RUN)'; Seconds = 0 })
}

function Test-GatePassed([string]$Name) {
    return [bool]($Gates | Where-Object { $_.Gate -eq $Name -and $_.Result -eq 'PASS' })
}

# Is this group part of the run?
function Test-Group([string]$Name) { return $Group -in 'all', $Name }

# The names of scripts/gates.txt for this run. Throws on a line without a known group: no job would run that gate.
function Get-ExpectedGates {
    foreach ($line in Get-Content (Join-Path $Root 'scripts/gates.txt')) {
        if ($line.StartsWith('#')) { continue }
        if ($line -cnotmatch '^(checks|image|both)\|([^|]+)$') { throw "scripts/gates.txt: unknown line '$line'" }
        if ($Group -eq 'all' -or $Matches[1] -in 'both', $Group) { $Matches[2] }
    }
}

function Test-Command([string]$Name) { return [bool](Get-Command $Name -CommandType Application -ErrorAction SilentlyContinue) }

function Test-Docker {
    if (-not (Test-Command 'docker')) { return $false }
    try { docker info *> $null; return $true } catch { return $false }
}

# ------------------------------------------------------------------------------------- gate bodies
function Test-Toolchain {
    $ok = $true
    $want = (Get-Content '.node-version' -Raw).Trim()
    $have = (node --version).TrimStart('v')
    Write-Host "node   required $want, found $have"
    if ($have -ne $want) { $ok = $false }
    $want = ((Get-Content 'package.json' -Raw | ConvertFrom-Json).packageManager -split '@')[1]
    $have = (pnpm --version).Trim()
    Write-Host "pnpm   required $want, found $have"
    if ($have -ne $want) { $ok = $false }
    # Exact SDK pin from global.json (stricter than its latestPatch roll-forward, so local and CI match).
    $want = (Get-Content 'global.json' -Raw | ConvertFrom-Json).sdk.version
    $have = (dotnet --version).Trim()
    Write-Host "dotnet required $want, found $have"
    if ($have -ne $want) { $ok = $false }
    # Shared runtimes: build/test hosts roll forward to the highest installed patch of the same major.minor,
    # which must be at least $DotnetRuntimeMin (docs/DEPENDENCIES.md section 7.6, T02 review S-02).
    $line = "$($DotnetRuntimeMin.Major).$($DotnetRuntimeMin.Minor)"
    $runtimes = @(dotnet --list-runtimes)
    foreach ($fw in 'Microsoft.NETCore.App', 'Microsoft.AspNetCore.App') {
        $found = $runtimes |
            ForEach-Object { if ($_ -match "^$([regex]::Escape($fw)) (\d+\.\d+\.\d+) ") { [version]$Matches[1] } } |
            Where-Object { $_.Major -eq $DotnetRuntimeMin.Major -and $_.Minor -eq $DotnetRuntimeMin.Minor } |
            Sort-Object -Descending | Select-Object -First 1
        Write-Host "runtime $fw required >= $DotnetRuntimeMin (highest $line.x), found $(if ($found) { $found } else { 'none' })"
        if (-not $found -or $found -lt $DotnetRuntimeMin) { $ok = $false }
    }
    if (-not $ok) { throw 'toolchain versions do not match the pins' }
}

function Invoke-GitleaksScan {
    docker run --rm --network none -v "${RootMount}:/src:ro" --entrypoint sh $GitleaksImage /src/scripts/gitleaks-scan.sh
}

function Invoke-SemgrepRuleTests {
    # semgrep --test needs the rules and fixtures in a non-hidden directory; copy them inside the container.
    docker run --rm --network none -v "${RootMount}:/src:ro" $SemgrepImage sh -c 'mkdir -p /tmp/rules && cp /src/.semgrep/alias.* /tmp/rules/ && cd /tmp/rules && semgrep --test --strict --metrics=off --disable-version-check .'
}

function Invoke-SemgrepScanRegistry {
    # One container: download + hash the packs, compare with the baseline, run the scan (--strict --error,
    # default nosemgrep handling for registry rules). Inventory JSON -> artifacts/semgrep-rules.json; log on stderr.
    docker run --rm -v "${RootMount}:/src:ro" -w /src $SemgrepImage `
        python3 /src/scripts/semgrep-registry.py --baseline /src/.semgrep/registry-baseline.txt @SemgrepRegistryPacks `
        > (Join-Path $Artifacts 'semgrep-rules.json')
}

function Invoke-SemgrepScanAlias {
    # ALIAS rules cannot be silenced with "nosemgrep" comments (review finding S-02); runs offline.
    docker run --rm --network none -v "${RootMount}:/src:ro" -w /src $SemgrepImage semgrep scan --metrics=off --disable-version-check --strict --error --disable-nosem --config .semgrep/alias.yml .
}

# Common Trivy invocation. /src/.git is masked by an empty tmpfs: Trivy does not need git metadata and
# its git "dirty" check is very slow on Windows bind mounts. bin/ and obj/ are derived build output whose
# packages come from the scanned lock files; node_modules stays visible because licences are read there.
# The vulnerability DB cache is the Docker volume alias-trivy-cache, or the host directory TRIVY_CACHE_DIR
# when set (CI caches that directory; on Linux the container then runs as the calling user).
function Get-TrivyCacheArgs {
    if ($env:TRIVY_CACHE_DIR) {
        New-Item -ItemType Directory -Force -Path $env:TRIVY_CACHE_DIR | Out-Null
        $cacheArgs = @('-v', "$(ConvertTo-HostPath $env:TRIVY_CACHE_DIR):/cache")
        if ($IsLinux) { $cacheArgs += @('--user', "$(id -u):$(id -g)") }
        return $cacheArgs
    }
    return @('-v', "${TrivyCacheVolume}:/cache")
}

function Invoke-Trivy {
    $cacheArgs = Get-TrivyCacheArgs
    docker run --rm -v "${RootMount}:/src:ro" --mount 'type=tmpfs,destination=/src/.git' `
        -v "$(ConvertTo-HostPath $NuGetDir):/nuget:ro" -e NUGET_PACKAGES=/nuget `
        @cacheArgs $TrivyImage @args
}
$TrivyFs = @('fs', '--cache-dir', '/cache', '--disable-telemetry', '--skip-version-check', '--config', '/src/trivy.yaml',
    '--include-dev-deps', '--skip-dirs', '**/bin', '--skip-dirs', '**/obj', '--skip-dirs', 'artifacts', '--skip-dirs', '.claude/worktrees', '--quiet',
    '--ignorefile=')
# Report conversion runs offline (no network: no telemetry or version checks; convert has no flags for them).
function Invoke-TrivyConvert {
    docker run --rm --network none -v "$(ConvertTo-HostPath $Artifacts):/artifacts:ro" $TrivyImage convert --quiet '--ignorefile=' @args
}

function Assert-NuGetFolder {
    if (-not (Test-Path $NuGetDir)) { throw "NuGet packages folder not found: $NuGetDir (run dotnet restore first)" }
}

function Invoke-TrivyVulnerabilities {
    Assert-NuGetFolder
    # The report is decoded as UTF-8 (see OutputEncoding above) and written as UTF-8.
    Invoke-Trivy @TrivyFs --scanners vuln --severity 'UNKNOWN,LOW,MEDIUM,HIGH,CRITICAL' --format json --list-all-pkgs /src > (Join-Path $Artifacts 'trivy-vuln.json')
    Write-Host '-- all findings (information, unfiltered; only HIGH and CRITICAL fail the gate)'
    Invoke-TrivyConvert --format table /artifacts/trivy-vuln.json
    Write-Host '-- gate: HIGH,CRITICAL (accepted only if declared by an approved exception: docs/exceptions.json trivyIgnore)'
    node scripts/check-exceptions.mjs --trivy-gate artifacts/trivy-vuln.json
}

function Invoke-TrivyLicenses {
    Assert-NuGetFolder
    # trivy.yaml classifies licences; CRITICAL = denied (AGPL, GPL, SSPL, Commons Clause, non-commercial),
    # HIGH = restricted, UNKNOWN = not on the allow-list. Any of them fails the gate.
    Invoke-Trivy @TrivyFs --scanners license --severity 'UNKNOWN,HIGH,CRITICAL' --exit-code 1 --format table /src
}

function New-Sbom {
    $report = Join-Path $Artifacts 'trivy-vuln.json'
    if (-not (Test-Path $report) -or (Get-Item $report).Length -eq 0) { throw "missing $report" }
    $sbom = Join-Path $Artifacts 'sbom.cdx.json'
    Invoke-TrivyConvert --format cyclonedx /artifacts/trivy-vuln.json > $sbom
    $bom = Get-Content $sbom -Raw | ConvertFrom-Json
    $count = @($bom.components).Count
    Write-Host "CycloneDX $($bom.specVersion): $count components -> artifacts/sbom.cdx.json"
    if ($bom.bomFormat -ne 'CycloneDX' -or $count -eq 0) { throw 'SBOM is not a non-empty CycloneDX document' }
}

# ------------------------------------------------------------------------------------------- run
New-Item -ItemType Directory -Force -Path $Artifacts | Out-Null
$ExceptionWarnings = Join-Path $Artifacts 'exceptions-warnings.txt'
Set-Content -Path $ExceptionWarnings -Value $null -NoNewline   # rewritten by the exception-expiry gate
Write-Host "ALIAS CI (PowerShell) - $([DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')) - $Root - gates: $Group"

if (Test-Group 'checks') {
if ((Test-Command 'node') -and (Test-Command 'pnpm') -and (Test-Command 'dotnet')) { Invoke-Gate 'toolchain versions' { Test-Toolchain } }
else { Skip-Gate 'toolchain versions' 'node, pnpm or dotnet not on PATH' }

# Approved exceptions (docs/exceptions.json): fail after expiry while the issue is still present.
if (Test-Command 'node') { Invoke-Gate 'exception expiry' { node scripts/check-exceptions.test.mjs; node scripts/check-exceptions.mjs } }
else { Skip-Gate 'exception expiry' 'node not on PATH' }

# .NET
if (Test-Command 'dotnet') { Invoke-Gate 'dotnet restore --locked-mode' { dotnet restore $Solution --locked-mode } }
else { Skip-Gate 'dotnet restore --locked-mode' 'dotnet not on PATH' }
if (Test-GatePassed 'dotnet restore --locked-mode') {
    Invoke-Gate 'dotnet format --verify-no-changes' { dotnet format $Solution --verify-no-changes --no-restore }
    Invoke-Gate 'dotnet build -c Release' { dotnet build $Solution -c Release --no-restore }
}
else {
    Skip-Gate 'dotnet format --verify-no-changes' 'restore failed or not run'
    Skip-Gate 'dotnet build -c Release' 'restore failed or not run'
}
if (Test-GatePassed 'dotnet build -c Release') { Invoke-Gate 'dotnet test -c Release' { dotnet test --solution $Solution -c Release --no-build } }
else { Skip-Gate 'dotnet test -c Release' 'build failed or not run' }
}

# Web
if (Test-Command 'pnpm') { Invoke-Gate 'pnpm install --frozen-lockfile' { pnpm install --frozen-lockfile } }
else { Skip-Gate 'pnpm install --frozen-lockfile' 'pnpm not on PATH' }
if (Test-Group 'checks') {
$webSteps = [ordered]@{
    'web format:check' = { pnpm run format:check }
    'web lint'         = { pnpm -r lint }
    'web typecheck'    = { pnpm -r typecheck }
    'web test'         = { pnpm -r test }
    'web build'        = { pnpm -r build }
}
foreach ($step in $webSteps.GetEnumerator()) {
    if (Test-GatePassed 'pnpm install --frozen-lockfile') { Invoke-Gate $step.Key $step.Value }
    else { Skip-Gate $step.Key 'pnpm install failed or not run' }
}

# Security (pinned Docker images, repository mounted read-only)
$securityGates = [ordered]@{
    'gitleaks (history + working tree)'     = { Invoke-GitleaksScan }
    'semgrep rule tests'                    = { Invoke-SemgrepRuleTests }
    'semgrep scan (registry packs)'         = { Invoke-SemgrepScanRegistry }
    'semgrep scan (ALIAS rules, nosem off)' = { Invoke-SemgrepScanAlias }
    'trivy vulnerabilities (HIGH,CRITICAL)' = { Invoke-TrivyVulnerabilities }
    'trivy licences'                        = { Invoke-TrivyLicenses }
    'sbom (CycloneDX)'                      = { New-Sbom }
}
$dockerOk = Test-Docker
foreach ($g in $securityGates.GetEnumerator()) {
    if ($dockerOk) { Invoke-Gate $g.Key $g.Value }
    else { Skip-Gate $g.Key 'Docker engine unavailable' }
}
}

if (Test-Group 'image') {
# The shipped image: built from this tree and scanned, no exceptions. The self-test proves that the evaluation can fail.
if (-not (Test-Command 'node')) { Skip-Gate 'container scan (host image)' 'node not on PATH' }
elseif (-not (Test-Docker)) { Skip-Gate 'container scan (host image)' 'Docker engine unavailable' }
else { Invoke-Gate 'container scan (host image)' { node scripts/container-scan.test.mjs; node scripts/container-scan.mjs } }

# End to end: Playwright against the delivered image, in a disposable stack (tests/e2e/run.mjs). Last, because it is the
# longest. The script exits with 69 when Docker or a browser is missing. No retries.
if (-not (Test-GatePassed 'pnpm install --frozen-lockfile')) { Skip-Gate 'e2e (Playwright, axe)' 'pnpm install failed or not run' }
elseif (-not (Test-Docker)) { Skip-Gate 'e2e (Playwright, axe)' 'Docker engine unavailable' }
else { Invoke-Gate 'e2e (Playwright, axe)' { node tests/e2e/run.mjs } }
}

# ----------------------------------------------------------------------------------------- summary
Write-Host ''
Write-Host ('{0,-42} {1,-16} {2}' -f 'GATE', 'RESULT', 'SECONDS')
Write-Host ('-' * 72)
foreach ($g in $Gates) { Write-Host ('{0,-42} {1,-16} {2}' -f $g.Gate, $g.Result, $g.Seconds) }
Write-Host ('-' * 72)
if ((Test-Path $ExceptionWarnings) -and (Get-Item $ExceptionWarnings).Length -gt 0) {
    Write-Host 'WARNINGS (exception expiry):'
    Get-Content $ExceptionWarnings | ForEach-Object { Write-Host $_ }
}
$failed = @($Gates | Where-Object { $_.Result -ne 'PASS' }).Count
$expected = try { @(Get-ExpectedGates) -join "`n" } catch { Write-Host $_.Exception.Message; '' }
if ($expected -cne (@($Gates.Gate) -join "`n")) {
    Write-Host "CI RESULT: FAIL (the gates above are not those of scripts/gates.txt for '$Group')"
    exit 1
}
if ($failed -eq 0) {
    Write-Host "CI RESULT: PASS ($($Gates.Count) gates)"
    exit 0
}
Write-Host "CI RESULT: FAIL ($failed of $($Gates.Count) gates not passed)"
exit 1
