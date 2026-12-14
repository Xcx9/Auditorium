[CmdletBinding()]
param([string]$OutputDirectory = "")

$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $repositoryRoot 'artifacts/windows-x64'
}
$project = Join-Path $repositoryRoot 'Auditorium.Web/Auditorium.Web.csproj'
& dotnet publish $project -p:PublishProfile=WindowsDesktop -o $OutputDirectory
if ($LASTEXITCODE -ne 0) { throw 'Windows publication failed.' }
$archive = "$OutputDirectory.zip"
Compress-Archive -Path (Join-Path $OutputDirectory '*') -DestinationPath $archive -Force
Write-Host "Ready: $OutputDirectory"
Write-Host "Archive: $archive"
Write-Host 'Copy the entire folder to Windows and double-click Auditorium.Web.exe.'
