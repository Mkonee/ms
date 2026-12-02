param(
    [string]$Version = "1.0.0",
    [switch]$SkipTests,
    [string]$OutputRoot = ""
)

$ErrorActionPreference = 'Stop'

function Invoke-Checked {
    param(
        [string]$Description,
        [scriptblock]$Command
    )
    Write-Host "==> $Description" -ForegroundColor Cyan
    & $Command
    if ($LASTEXITCODE -ne 0) {
        throw "$Description failed with exit code $LASTEXITCODE."
    }
}

$cleanVersion = ($Version.Trim() -replace '^v', '')
if ($cleanVersion -notmatch '^\d+\.\d+\.\d+(?:[-+].+)?$') {
    throw "Invalid version '$Version'. Expected semantic version such as '1.0.0' or 'v1.0.0'."
}
$assemblyVersion = ($cleanVersion -split '[-+]')[0]

$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$sln = Join-Path $root "StadiaControllerAdvanced.sln"
$appProj = Join-Path $root "src\StadiaController.App\StadiaController.App.csproj"

if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
    $OutputRoot = Join-Path $root "artifacts"
}

$publishBase = Join-Path $OutputRoot "publish"
$frameworkDir = Join-Path $publishBase "framework-dependent"
$singleFileDir = Join-Path $publishBase "win-x64-singlefile"
$releaseDir = Join-Path $OutputRoot "release"

foreach ($dir in @($publishBase, $releaseDir)) {
    if (Test-Path $dir) {
        Remove-Item -Path $dir -Recurse -Force
    }
}

New-Item -ItemType Directory -Path $frameworkDir -Force | Out-Null
New-Item -ItemType Directory -Path $singleFileDir -Force | Out-Null
New-Item -ItemType Directory -Path $releaseDir -Force | Out-Null

Invoke-Checked "Restoring NuGet packages" {
    dotnet restore $sln
}

if (-not $SkipTests) {
    Invoke-Checked "Running xUnit test suite (Release)" {
        dotnet test $sln -c Release --no-restore --verbosity normal
    }
}
else {
    Write-Warning "Skipping unit tests because -SkipTests was specified."
}

Invoke-Checked "Publishing Framework-Dependent (win-x64)" {
    dotnet publish $appProj `
        -c Release `
        -r win-x64 `
        --self-contained false `
        --no-restore `
        -p:Version=$assemblyVersion `
        -p:InformationalVersion=$cleanVersion `
        -p:DebugType=embedded `
        -o $frameworkDir
}

Invoke-Checked "Publishing Self-Contained Single-File .exe (win-x64)" {
    dotnet publish $appProj `
        -c Release `
        -r win-x64 `
        --self-contained true `
        --no-restore `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:Version=$assemblyVersion `
        -p:InformationalVersion=$cleanVersion `
        -p:DebugType=embedded `
        -o $singleFileDir
}

# Ensure profiles, README.md, LICENSE, and optional ViGEmClient.dll are placed in both publish folders
$requiredAssets = @(
    @{ Source = (Join-Path $root "README.md"); RelativeDest = "README.md" },
    @{ Source = (Join-Path $root "LICENSE"); RelativeDest = "LICENSE" },
    @{ Source = (Join-Path $root "profiles\Default-Xbox360.json"); RelativeDest = "profiles\Default-Xbox360.json" },
    @{ Source = (Join-Path $root "profiles\Default-DualShock4.json"); RelativeDest = "profiles\Default-DualShock4.json" }
)

foreach ($targetDir in @($frameworkDir, $singleFileDir)) {
    foreach ($asset in $requiredAssets) {
        if (-not (Test-Path $asset.Source)) {
            throw "Required release asset not found: $($asset.Source)"
        }
        $destPath = Join-Path $targetDir $asset.RelativeDest
        $destParent = Split-Path -Path $destPath -Parent
        if (-not (Test-Path $destParent)) {
            New-Item -ItemType Directory -Path $destParent -Force | Out-Null
        }
        Copy-Item -Path $asset.Source -Destination $destPath -Force
    }

    # Optional: copy user-supplied x64 ViGEmClient.dll if staged in repo/app directory
    $candidateVigemDlls = @(
        (Join-Path $root "src\StadiaController.App\ViGEmClient.dll"),
        (Join-Path $root "ViGEmClient.dll")
    )
    foreach ($dll in $candidateVigemDlls) {
        if (Test-Path $dll) {
            Copy-Item -Path $dll -Destination (Join-Path $targetDir "ViGEmClient.dll") -Force
            break
        }
    }
}

$exeSource = Join-Path $singleFileDir "StadiaController.App.exe"
if (-not (Test-Path $exeSource)) {
    throw "Expected single-file executable not found at $exeSource"
}

$standaloneExe = Join-Path $releaseDir "StadiaControllerAdvanced-v$cleanVersion-win-x64.exe"
Copy-Item -Path $exeSource -Destination $standaloneExe -Force

$scZip = Join-Path $releaseDir "StadiaControllerAdvanced-v$cleanVersion-win-x64-selfcontained.zip"
$fwZip = Join-Path $releaseDir "StadiaControllerAdvanced-v$cleanVersion-win-x64-framework-dependent.zip"

Write-Host "==> Creating release zip archives" -ForegroundColor Cyan
Compress-Archive -Path (Join-Path $singleFileDir "*") -DestinationPath $scZip -CompressionLevel Optimal -Force
Compress-Archive -Path (Join-Path $frameworkDir "*") -DestinationPath $fwZip -CompressionLevel Optimal -Force

Write-Host "==> Generating SHA256SUMS.txt" -ForegroundColor Cyan
$checksumFile = Join-Path $releaseDir "SHA256SUMS.txt"
$releaseArtifacts = Get-ChildItem -Path $releaseDir -File | Where-Object { $_.Name -ne "SHA256SUMS.txt" } | Sort-Object Name
$hashLines = foreach ($item in $releaseArtifacts) {
    $hash = (Get-FileHash -Path $item.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $($item.Name)"
}
Set-Content -Path $checksumFile -Value $hashLines -Encoding UTF8

Write-Host "`nRelease packaging completed successfully:" -ForegroundColor Green
Get-ChildItem -Path $releaseDir -File | ForEach-Object {
    Write-Host ("  - {0} ({1:N0} bytes)" -f $_.Name, $_.Length)
}
