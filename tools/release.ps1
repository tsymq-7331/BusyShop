param(
    [string]$Version = "",
    [switch]$SkipBuild
)

$ErrorActionPreference = "Stop"

$projectDir = Split-Path -Parent $PSScriptRoot
$csprojPath = Join-Path $projectDir "BusyShop.csproj"
$manifestPath = Join-Path $projectDir "BusyShop.json"

$manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
if ([string]::IsNullOrWhiteSpace($Version)) {
    $Version = ($manifest.version -replace '^v', '')
}
$tag = "v$Version"

Write-Host "=== BusyShop 一键构建与发布 ($tag) ===" -ForegroundColor Cyan

$sts2ReleaseInfo = "D:\Steam\steamapps\common\Slay the Spire 2\release_info.json"
if (Test-Path $sts2ReleaseInfo) {
    $gameInfo = Get-Content -LiteralPath $sts2ReleaseInfo -Raw -Encoding UTF8 | ConvertFrom-Json
    Write-Host "[INFO] 本地《杀戮尖塔2》版本: $($gameInfo.version) (commit: $($gameInfo.commit))"
}

if (-not $SkipBuild) {
    $env:DOTNET_ROLL_FORWARD = "Major"
    Write-Host "[STEP] 执行 Release 编译与 PCK 打包..."
    dotnet build $csprojPath -c Release --no-incremental
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet build 失败（退出码 $LASTEXITCODE）"
    }
}

$binDir = Join-Path $projectDir ".godot\mono\temp\bin\Release"
$releaseBase = Join-Path $projectDir "release"
$releaseRoot = Join-Path $releaseBase "BusyShop-release-$tag"
$releaseModDir = Join-Path $releaseRoot "BusyShop"
$zipPath = Join-Path $releaseBase "BusyShop-$tag.zip"

Write-Host "[STEP] 生成发布目录: $releaseRoot"
New-Item -ItemType Directory -Force -Path $releaseBase | Out-Null
if (Test-Path $releaseRoot) { Remove-Item -Recurse -Force $releaseRoot }
New-Item -ItemType Directory -Force -Path $releaseModDir | Out-Null

Copy-Item (Join-Path $binDir "BusyShop.dll") $releaseModDir
Copy-Item (Join-Path $binDir "BusyShop.pdb") $releaseModDir
Copy-Item (Join-Path $binDir "BusyShop.pck") $releaseModDir
Copy-Item $manifestPath $releaseModDir

Write-Host "[STEP] 打包压缩包: $zipPath"
if (Test-Path $zipPath) { Remove-Item -Force $zipPath }
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($fileName in @("BusyShop.dll", "BusyShop.json", "BusyShop.pck", "BusyShop.pdb")) {
        $src = Join-Path $releaseModDir $fileName
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $zip, $src, "BusyShop/$fileName", [System.IO.Compression.CompressionLevel]::Optimal
        ) | Out-Null
    }
} finally {
    $zip.Dispose()
}

$numericVersion = ($Version -replace '-.*$', '')
$dllInfo = (Get-Item (Join-Path $releaseModDir "BusyShop.dll")).VersionInfo
Write-Host "[INFO] DLL FileVersion=$($dllInfo.FileVersion), ProductVersion=$($dllInfo.ProductVersion)"
if ($dllInfo.FileVersion -ne "$numericVersion.0") {
    throw "BusyShop.dll FileVersion ($($dllInfo.FileVersion)) 与目标版本 ($numericVersion.0) 不一致！"
}

Write-Host "=== 发布打包完成：$tag ===" -ForegroundColor Green
Write-Host "[OUTPUT] 发布目录：$releaseRoot"
Write-Host "[OUTPUT] 压缩包：$zipPath"
