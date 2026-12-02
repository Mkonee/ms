param(
    [switch]$SelfContained
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot "..")
$proj = Join-Path $root "src\StadiaController.App\StadiaController.App.csproj"
$outDir = Join-Path $root "artifacts\win-x64"

$scFlag = if ($SelfContained) { "true" } else { "false" }

dotnet publish $proj -c Release -r win-x64 --self-contained $scFlag -o $outDir
exit $LASTEXITCODE
