param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug'
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot "..")
$proj = Join-Path $root "src\StadiaController.App\StadiaController.App.csproj"

dotnet run --project $proj -c $Configuration
exit $LASTEXITCODE
