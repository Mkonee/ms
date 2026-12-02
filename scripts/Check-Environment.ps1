$ErrorActionPreference = 'Stop'

Write-Host "=== Stadia Controller Advanced — Environment Check ===" -ForegroundColor Cyan
Write-Host "OS: $([System.Runtime.InteropServices.RuntimeInformation]::OSDescription)"
Write-Host "Arch: $([System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture)"

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) {
    Write-Error ".NET SDK ('dotnet') not found in PATH. Install .NET 10 SDK (x64)."
}

Write-Host "dotnet: $(& dotnet --version)"
$sdks = & dotnet --list-sdks
$hasNet10 = $sdks | Where-Object { $_ -match '^10\.' }
if (-not $hasNet10) {
    Write-Warning ".NET 10 SDK was not detected in 'dotnet --list-sdks'. Installed SDKs:"
    $sdks | ForEach-Object { Write-Host "  $_" }
} else {
    Write-Host ".NET 10 SDK detected." -ForegroundColor Green
}

$vigemLocal = Join-Path $PSScriptRoot "..\src\StadiaController.App\ViGEmClient.dll"
if (Test-Path $vigemLocal) {
    Write-Host "ViGEmClient.dll present in App folder." -ForegroundColor Green
} else {
    Write-Warning "ViGEmClient.dll not found in src\StadiaController.App\. Place x64 ViGEmClient.dll next to the app binary or on PATH."
}
