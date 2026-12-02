param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot "..")
$sln = Join-Path $root "StadiaControllerAdvanced.sln"

dotnet test $sln -c $Configuration --verbosity normal
exit $LASTEXITCODE
