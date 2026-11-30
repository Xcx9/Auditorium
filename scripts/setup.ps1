#Requires -Version 5.1
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    # Avoid system installation/UAC; use Microsoft's per-user installer directly.
    [switch]$UserInstall
)

$ErrorActionPreference = 'Stop'
try {
    . (Join-Path $PSScriptRoot 'environment.ps1')
    Push-Location -LiteralPath $script:RepositoryRoot
    try {
        Assert-Windows
        $script:Dotnet = Find-CompatibleDotnet
        if (-not $script:Dotnet) {
            $architecture = Get-NativeArchitecture
            $winget = Get-Command winget.exe -CommandType Application -ErrorAction SilentlyContinue
            if ($winget -and -not $UserInstall) {
                Write-Host 'Installing .NET 10 SDK with winget. Windows may request UAC consent.'
                try {
                    & $winget.Source install --id Microsoft.DotNet.SDK.10 --exact --source winget `
                        --architecture $architecture --silent --disable-interactivity `
                        --accept-package-agreements --accept-source-agreements
                    if ($LASTEXITCODE -ne 0) {
                        Write-Warning "winget returned $LASTEXITCODE; checking the installed SDK before fallback."
                    }
                }
                catch { Write-Warning "winget failed: $_" }
                $script:Dotnet = Find-CompatibleDotnet
            }
            if (-not $script:Dotnet) {
                Write-Host 'Installing .NET 10 SDK for this user (no administrator rights needed).'
                $temporaryDirectory = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())
                $null = New-Item -ItemType Directory -Path $temporaryDirectory
                $oldSecurityProtocol = [Net.ServicePointManager]::SecurityProtocol
                try {
                    [Net.ServicePointManager]::SecurityProtocol = $oldSecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
                    $installer = Join-Path $temporaryDirectory 'dotnet-install.ps1'
                    Invoke-WebRequest -UseBasicParsing -Uri 'https://dot.net/v1/dotnet-install.ps1' `
                        -OutFile $installer -TimeoutSec 120
                    # Isolate installer exit/variables and scope execution-policy bypass to this process.
                    $hostExecutable = (Get-Process -Id $PID).Path
                    & $hostExecutable -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $installer `
                        -Channel '10.0' -Quality GA -Architecture $architecture `
                        -InstallDir (Get-UserDotnetDirectory) -NoPath
                    if ($LASTEXITCODE -ne 0) { throw "Microsoft dotnet-install failed (exit $LASTEXITCODE)." }
                }
                finally {
                    [Net.ServicePointManager]::SecurityProtocol = $oldSecurityProtocol
                    Remove-Item -LiteralPath $temporaryDirectory -Recurse -Force
                }
                $script:Dotnet = Find-CompatibleDotnet
            }
        }
        if (-not $script:Dotnet) {
            throw 'No compatible SDK/runtime found after installation. See docs/SETUP.md: network, policy and SDK diagnostics.'
        }
        Use-Dotnet $script:Dotnet
        Invoke-Dotnet -Arguments @('restore', 'Auditorium.slnx')
        Invoke-Dotnet -Arguments @('tool', 'restore')
        Invoke-Dotnet -Arguments @('build', 'Auditorium.slnx', '--no-restore', '--configuration', $Configuration)
        Write-Host 'Setup complete. No database or application configuration was changed.'
        Write-Host 'Run: powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\run.ps1'
        Write-Host 'Database preparation is a separate manual operation: docs/database-migration.md.'
    }
    finally { Pop-Location }
}
catch {
    Write-Error "Setup failed: $_`nCheck network/proxy access to NuGet and Microsoft downloads, disk space and organization policies. See docs/SETUP.md." -ErrorAction Continue
    exit 1
}
