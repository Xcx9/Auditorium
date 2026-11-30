#Requires -Version 5.1
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
try {
    . (Join-Path $PSScriptRoot 'environment.ps1')
    Push-Location -LiteralPath $script:RepositoryRoot
    try {
        Assert-Windows
        $script:Dotnet = Find-CompatibleDotnet
        if (-not $script:Dotnet) { throw 'Compatible .NET 10 SDK and ASP.NET Core runtime not found. Run scripts/setup.ps1.' }
        Use-Dotnet $script:Dotnet
        Invoke-Dotnet -Arguments @('--list-sdks')
        Invoke-Dotnet -Arguments @('--list-runtimes')
        # Explicit local invocation: never silently use a global dotnet-ef version.
        Invoke-Dotnet -Arguments @('tool', 'run', 'dotnet-ef', '--version')
        Write-Host 'Environment is ready. This check did not build the solution or open a database.'
        Write-Host 'Git, Python, an IDE and SQLite GUI tools are not required for setup/build/run.'
    }
    finally { Pop-Location }
}
catch {
    Write-Error "Environment check failed: $_`nRun scripts/setup.ps1; for a missing local tool use dotnet tool restore from the repository root." -ErrorAction Continue
    exit 1
}
