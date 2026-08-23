<#
.SYNOPSIS
  Publish Cogas as a self-contained, single-file Windows build into dist/<rid>.

.EXAMPLE
  .\build.ps1
  .\build.ps1 -Rid win-x64 -Config Release
#>
param(
  [string]$Rid    = "win-x64",
  [string]$Config = "Release"
)

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

# Publish cannot overwrite a running exe; it fails part-way and leaves a stale
# binary behind that looks like a successful build.
$running = Get-Process -Name Cogas -ErrorAction SilentlyContinue
if ($running) {
    Write-Host "Stopping $($running.Count) running Cogas instance(s)..." -ForegroundColor Yellow
    $running | Stop-Process -Force
    Start-Sleep -Milliseconds 500
}

$pubDir = Join-Path $PSScriptRoot "dist\$Rid"
if (Test-Path $pubDir) {
    Write-Host "Clearing $pubDir ..." -ForegroundColor Cyan
    Remove-Item $pubDir -Recurse -Force
}

Write-Host "Running tests..." -ForegroundColor Cyan
dotnet test (Join-Path $PSScriptRoot "Tests\Cogas.Tests") -c $Config --nologo
if ($LASTEXITCODE -ne 0) { Write-Host "Tests failed - not publishing." -ForegroundColor Red; exit $LASTEXITCODE }

# Published as a normal folder of assemblies rather than one packed exe. A
# single-file build has to unpack itself to a temp directory on every cold start
# before anything runs, and the installer copies a directory either way.
Write-Host "`nPublishing Cogas for $Rid ($Config)..." -ForegroundColor Cyan
dotnet publish (Join-Path $PSScriptRoot "Cogas.csproj") -c $Config -r $Rid --self-contained `
    -p:PublishSingleFile=false -p:DebugType=embedded `
    -o $pubDir --nologo
if ($LASTEXITCODE -ne 0) {
    Write-Host "PUBLISH FAILED - the binary in $pubDir is STALE." -ForegroundColor Red
    exit $LASTEXITCODE
}

$exe = Join-Path $pubDir "Cogas.exe"
if (-not (Test-Path $exe)) { throw "Publish reported success but $exe is missing." }

$files = Get-ChildItem $pubDir -Recurse -File
Write-Host "`nDone. Output: $pubDir" -ForegroundColor Green
Write-Host ("  Cogas.exe: {0} MB" -f [math]::Round((Get-Item $exe).Length / 1MB, 1))
Write-Host ("  payload:   {0} files, {1} MB total" -f `
    $files.Count, [math]::Round(($files | Measure-Object Length -Sum).Sum / 1MB, 1))
