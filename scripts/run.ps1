#Requires -Version 5.1
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug'
)

$ErrorActionPreference = 'Stop'
try {
    . (Join-Path $PSScriptRoot 'environment.ps1')
    Push-Location -LiteralPath $script:RepositoryRoot
    try {
        Assert-Windows
        $script:Dotnet = Find-CompatibleDotnet
        if (-not $script:Dotnet) { throw 'Compatible .NET 10 SDK/runtime not found. Run scripts/setup.ps1.' }
        Use-Dotnet $script:Dotnet
        Write-Host 'Starting http://localhost:5053 (Ctrl+C to stop). No migration/import command is run.'
        # Existing HTTP profile avoids installing or trusting an HTTPS certificate.
        Invoke-Dotnet -Arguments @('run', '--project', 'Auditorium.Web/Auditorium.Web.csproj',
            '--launch-profile', 'http', '--configuration', $Configuration)
    }
    finally { Pop-Location }
}
catch {
    Write-Error "Run failed: $_`nRun setup first. If port 5053 is busy, stop the other instance. See docs/SETUP.md." -ErrorAction Continue
    exit 1
}
