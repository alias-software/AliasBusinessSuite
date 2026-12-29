# ALIAS CRM demo on this computer (docs/runbooks/DEMO.md). The same commands as deploy/demo.sh.
# Works in Windows PowerShell 5.1 and PowerShell 7. ALIAS_DEMO_PORT changes the port (default 5443).
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [ValidateSet('start', 'stop', 'status', 'password', 'sync', 'audit', 'certificate', 'reset')]
    [string]$Command
)

# Not 'Stop': Windows PowerShell 5.1 would turn docker's progress output on stderr into an error. Exit codes are checked.
$ErrorActionPreference = 'Continue'
$ComposeFile = Join-Path $PSScriptRoot 'compose.demo.yml'
$CertificateFolder = Join-Path $PSScriptRoot '.demo'
$CertificateFile = Join-Path $CertificateFolder 'localhost.crt'
if (-not $env:ALIAS_DEMO_PORT) { $env:ALIAS_DEMO_PORT = '5443' }

function Stop-WithError([string]$Message) {
    Write-Host "ERROR: $Message" -ForegroundColor Red
    exit 1
}

# The project name is given here because COMPOSE_PROJECT_NAME would win over the one in the file.
function Invoke-Compose { docker compose --project-name alias-crm-demo --file $ComposeFile @args }

function New-RandomHex {
    $bytes = New-Object byte[] 24
    $generator = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $generator.GetBytes($bytes) } finally { $generator.Dispose() }
    return -join ($bytes | ForEach-Object { $_.ToString('x2') })
}

function Test-Port {
    $client = New-Object System.Net.Sockets.TcpClient
    try { $client.Connect('127.0.0.1', [int]$env:ALIAS_DEMO_PORT); return $true } catch { return $false } finally { $client.Dispose() }
}

function Show-DemoFile([string]$Name) {
    docker volume inspect alias-crm-demo_secrets *> $null
    if ($LASTEXITCODE -ne 0) { Stop-WithError 'the demo was never started.' }
    Invoke-Compose --progress quiet run --rm --no-deps -T show $Name
    if ($LASTEXITCODE -ne 0) { Stop-WithError 'the file could not be read.' }
}

function Test-Running { return [bool](Invoke-Compose ps --status running --quiet host) }

function Invoke-Scenario([string]$Step) {
    if (-not (Test-Running)) { Stop-WithError 'the demo is not running. Start it first.' }
    Invoke-Compose --progress quiet run --rm --no-deps -T scenario $Step
    if ($LASTEXITCODE -ne 0) { Stop-WithError 'the step failed (see above).' }
}

function Start-Demo {
    # Synthetic values for the mock ERP, new at each start; passed through the environment, never as arguments.
    $env:ALIAS_DEMO_ERP_ATLAS = New-RandomHex
    $env:ALIAS_DEMO_ERP_OASIS = New-RandomHex
    $state = 'the start was interrupted.'
    try {
        Write-Host 'Starting the demo. The first start takes several minutes.'
        Invoke-Compose up --build --detach --wait --wait-timeout 300 host
        if ($LASTEXITCODE -eq 0 -and (Test-Port)) { $state = 'ready' }
        else {
            Write-Host '--- last log lines'
            Invoke-Compose logs --tail 20
            $state = 'the demo did not start (see above).'
        }
    }
    finally {
        # Also runs after Ctrl+C, when nothing below this block does.
        Remove-Item Env:ALIAS_DEMO_ERP_ATLAS, Env:ALIAS_DEMO_ERP_OASIS -ErrorAction SilentlyContinue
        if ($state -ne 'ready') {
            [Console]::Error.WriteLine('Stopping the demo...')
            Invoke-Compose down *> $null
            $result = if ($LASTEXITCODE -eq 0) { 'Everything was stopped; the data is kept.' }
            else { "It could not be stopped either: run 'deploy\demo.ps1 stop'." }
            [Console]::Error.WriteLine("ERROR: $state $result")
        }
    }

    if ($state -ne 'ready') { exit 1 }
    Write-Host ''
    Write-Host "The demo is ready:  https://localhost:$($env:ALIAS_DEMO_PORT)"
    Write-Host 'Password:           deploy\demo.ps1 password'
    Write-Host 'Stop it after use:  deploy\demo.ps1 stop'
}

if ($env:ALIAS_DEMO_PORT -notmatch '^[0-9]{1,5}$') { Stop-WithError 'ALIAS_DEMO_PORT must be a port number.' }
if (-not (Get-Command docker -ErrorAction SilentlyContinue)) { Stop-WithError 'Docker is not installed.' }
docker info *> $null
if ($LASTEXITCODE -ne 0) { Stop-WithError 'Docker is not running. Start Docker Desktop and try again.' }

switch ($Command) {
    'start' { Start-Demo }
    'stop' {
        Invoke-Compose down
        if ($LASTEXITCODE -ne 0) { Stop-WithError 'the demo could not be stopped.' }
        Write-Host 'The demo is stopped. The data is kept.'
    }
    'status' {
        Invoke-Compose ps --all
        if (Test-Running) {
            $published = "$(Invoke-Compose port host 8443)" -replace '^127\.0\.0\.1', 'localhost'
            Write-Host "Running. Address: https://$published"
        }
        else { Write-Host 'Not running.' }
    }
    'password' { Show-DemoFile 'show-password' }
    'sync' { Invoke-Scenario 'sync' }
    'audit' { Invoke-Scenario 'audit' }
    'certificate' {
        $certificate = Show-DemoFile 'show-certificate'
        New-Item -ItemType Directory -Force $CertificateFolder | Out-Null
        [System.IO.File]::WriteAllLines($CertificateFile, [string[]]$certificate)
        Write-Host "Certificate (public part, no key): $CertificateFile"
    }
    'reset' {
        Write-Host "This deletes the demo's data, passwords and certificate. Nothing else on this computer is touched."
        $answer = Read-Host 'Type RESET to continue'
        if ($answer -cne 'RESET') { Stop-WithError 'nothing was deleted.' }
        Invoke-Compose down --volumes
        if ($LASTEXITCODE -ne 0) { Stop-WithError 'the demo could not be reset.' }
        # The only file these scripts create; the folder goes only if it is empty.
        if (Test-Path $CertificateFile) { Remove-Item $CertificateFile }
        if ((Test-Path $CertificateFolder) -and -not (Get-ChildItem $CertificateFolder -Force)) { Remove-Item $CertificateFolder }
        Write-Host 'The demo is reset. The next start creates new data and a new password.'
    }
}
