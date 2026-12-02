param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot "..")
$sln = Join-Path $root "StadiaControllerAdvanced.sln"

dotnet restore $sln
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

dotnet build $sln -c $Configuration -p:Platform=x64 --no-restore
exit $LASTEXITCODE
