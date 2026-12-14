# AggPanSearch - Admin-only Release pack script (Windows)
# Run from repo root:
#   powershell -NoProfile -ExecutionPolicy Bypass -File .\Document\Deployment\pack-publish-admin.ps1
# Flow: clean old Admin output -> dotnet publish Admin (frontend + backend, net10.0 Release)
#     -> keep web.config (IIS hosting REQUIRED) / delete Resource -> slim runtimes to win/win-x64
#     -> standard zip -> Publish/Publish.Admin.zip (no top-level "Admin/" folder prefix: zip root = publish root)
# Scope: Admin station only (AggPanSearch.Web). Api is NOT republished.
$ErrorActionPreference = 'Stop'
$repo    = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$publish = Join-Path $repo 'Publish'
$zipPath = Join-Path $publish 'Publish.Admin.zip'
$top     = 'Admin'

# 1) Clean old output
Remove-Item (Join-Path $publish $top) -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item $zipPath -Force -ErrorAction SilentlyContinue

# 2) Publish Admin project (net10.0 Release)
$outDir = Join-Path $publish $top
$csproj = Join-Path $repo 'AggPanSearch.Web\AggPanSearch.Web\AggPanSearch.Web.csproj'
& dotnet publish $csproj -c Release -o $outDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }
if (-not (Test-Path (Join-Path $outDir 'AggPanSearch.Admin.Web.dll'))) {
    throw 'dotnet publish did not produce expected output: AggPanSearch.Admin.Web.dll'
}

# 3) Keep web.config (IIS hosting config) and Resource (Resource\ModePreview ships with the app and is
#    referenced as Resource/ModePreview/{mode}.png by the image-generation dialog); only runtime dirs are cleared
foreach ($sub in 'Collect','Complaint','Export') {
    $runtimeDir = Join-Path $publish "$top\Resource\$sub"
    if (Test-Path $runtimeDir) {
        Remove-Item $runtimeDir -Recurse -Force -ErrorAction SilentlyContinue
        Write-Host "  [clean] $top\Resource\$sub"
    }
}
$webConfig = Join-Path $publish "$top\web.config"
if (-not (Test-Path $webConfig)) {
    throw "dotnet publish did not produce $top\web.config (required for IIS hosting)"
}
if (-not (Test-Path (Join-Path $publish "$top\Resource\ModePreview"))) {
    throw "dotnet publish did not copy $top\Resource\ModePreview (mode preview images are required)"
}
Write-Host "  [keep] $top\web.config, $top\Resource\ModePreview"

# 3.5) Slim runtimes: keep only Windows x64 native assets (Windows-only)
# Full FDD publish brings android/linux/osx/unix/win-x86/win-arm64 RID dirs which are useless for
# Windows deployment. Keep runtimes\win (managed fallback) and runtimes\win-x64 (native: libSkiaSharp.dll,
# SqlClient.SNI.dll, sni.dll).
$rt = Join-Path $publish "$top\runtimes"
if (Test-Path $rt) {
    Get-ChildItem $rt -Directory |
        Where-Object { $_.Name -notin @('win', 'win-x64') } |
        ForEach-Object {
            Remove-Item $_.FullName -Recurse -Force -ErrorAction Stop
            Write-Host "  [slim] removed runtimes\$($_.Name)"
        }
}

# 4) Standard zip pack (forward-slash entries; extractable by Explorer / WinRAR / 7-Zip)
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    $root  = Join-Path $publish $top
    # Windows-only: skip .gz/.br precompressed copies (they exist for Linux nginx; IIS compresses on demand)
    $files = Get-ChildItem $root -Recurse -File | Where-Object { $_.Extension -notin @('.gz', '.br') }
    $count = 0
    foreach ($f in $files) {
        $rel  = $f.FullName.Substring($root.Length + 1)
        $name = ($rel -replace '\\', '/')
        $entry = $zip.CreateEntry($name, [System.IO.Compression.CompressionLevel]::Optimal)
        $es = $entry.Open()
        $stream = [System.IO.File]::OpenRead($f.FullName)
        try { $stream.CopyTo($es) } finally { $stream.Dispose(); $es.Dispose() }
        $count++
    }
    Write-Host "  $top : $count files"
} finally {
    $zip.Dispose()
}
$sizeMB = [math]::Round((Get-Item $zipPath).Length / 1MB, 1)
Write-Host "Done: Publish.Admin.zip ($sizeMB MB)"