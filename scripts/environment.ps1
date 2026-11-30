# Shared by the entry points; compatible with Windows PowerShell 5.1.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$script:RepositoryRoot = Split-Path -Parent $PSScriptRoot

function Get-NativeArchitecture {
    $architecture = $env:PROCESSOR_ARCHITEW6432
    if (-not $architecture) { $architecture = $env:PROCESSOR_ARCHITECTURE }
    switch ($architecture) {
        'AMD64' { return 'x64' }
        'ARM64' { return 'arm64' }
        'x86' { return 'x86' }
        default { throw "Unsupported OS architecture '$architecture'. Use Windows 10/11 x64, ARM64 or x86." }
    }
}

function Assert-Windows {
    if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) {
        throw 'These scripts require Windows 10/11. See docs/SETUP.md for Linux commands.'
    }
    $os = Get-CimInstance Win32_OperatingSystem -ErrorAction Stop
    if ([int]$os.ProductType -ne 1 -or [int]$os.BuildNumber -lt 10240) {
        throw "Unsupported OS: $($os.Caption). Use Windows 10/11."
    }
    Write-Host "OS: $($os.Caption); architecture: $(Get-NativeArchitecture); PowerShell: $($PSVersionTable.PSVersion)"
}

function Get-UserDotnetDirectory {
    if (-not $env:LOCALAPPDATA) { throw 'LOCALAPPDATA is not defined.' }
    return Join-Path $env:LOCALAPPDATA "Auditorium\dotnet\$(Get-NativeArchitecture)"
}

function Find-CompatibleDotnet {
    # Resolve global.json from the repository, not from the caller's directory.
    $candidates = @()
    $command = Get-Command dotnet.exe -CommandType Application -ErrorAction SilentlyContinue
    if ($command) { $candidates += $command.Source }
    $nativeProgramFiles = $env:ProgramW6432
    if (-not $nativeProgramFiles) { $nativeProgramFiles = $env:ProgramFiles }
    if ($nativeProgramFiles) { $candidates += Join-Path $nativeProgramFiles 'dotnet\dotnet.exe' }
    if ($env:LOCALAPPDATA) { $candidates += Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe' }
    if ($env:USERPROFILE) { $candidates += Join-Path $env:USERPROFILE '.dotnet\dotnet.exe' }
    $candidates += Join-Path (Get-UserDotnetDirectory) 'dotnet.exe'
    foreach ($candidate in ($candidates | Select-Object -Unique)) {
        if (-not (Test-Path -LiteralPath $candidate -PathType Leaf)) { continue }
        try {
            $version = & $candidate --version 2>$null
            $versionExit = $LASTEXITCODE
            if ($versionExit -ne 0 -or "$version" -notmatch '^10\.0\.\d+$') { continue }
            $runtimes = & $candidate --list-runtimes 2>$null
            if ($LASTEXITCODE -eq 0 -and
                ($runtimes -match '^Microsoft.NETCore.App 10\.0\.\d+ ') -and
                ($runtimes -match '^Microsoft.AspNetCore.App 10\.0\.\d+ ')) {
                return $candidate
            }
        }
        catch { Write-Verbose "Cannot use ${candidate}: $_" }
    }
    return $null
}

function Use-Dotnet([string]$Executable) {
    # Process only: no registry, machine PATH, or other SDK installation is changed.
    $directory = Split-Path -Parent $Executable
    $env:DOTNET_ROOT = $directory
    $env:PATH = $directory + [IO.Path]::PathSeparator + $env:PATH
    Write-Host "dotnet: $Executable"
    & $Executable --version
    if ($LASTEXITCODE -ne 0) { throw 'SDK selection failed. Check global.json and dotnet --info.' }
}

function Invoke-Dotnet([string[]]$Arguments) {
    & $script:Dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($Arguments -join ' ') failed (exit $LASTEXITCODE). See the diagnostic output above."
    }
}
