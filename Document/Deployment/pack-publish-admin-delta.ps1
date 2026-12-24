# AggPanSearch - Admin delta export (Windows): export ONLY files changed since the previous publish, NO zip.
# Usage (repo root):
#   powershell -NoProfile -ExecutionPolicy Bypass -File .\Document\Deployment\pack-publish-admin-delta.ps1
#   powershell -NoProfile -ExecutionPolicy Bypass -File .\Document\Deployment\pack-publish-admin-delta.ps1 -KeepBaseline
# Output: Publish\Admin.Delta-<yyyyMMdd-HHmmss>\ (upload dir as-is) + Publish\Admin.Delta-<stamp>.report.txt
param([switch]$KeepBaseline)

$ErrorActionPreference = 'Stop'
$repo      = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$publish   = Join-Path $repo 'Publish'
$top       = 'Admin'
$baseDir   = Join-Path $publish $top
$stageRoot = Join-Path $publish '.delta-stage'
$stageDir  = Join-Path $stageRoot $top

# 1) publish into staging (never touch the baseline before diffing)
Remove-Item $stageRoot -Recurse -Force -ErrorAction SilentlyContinue
& dotnet publish (Join-Path $repo 'AggPanSearch.Web\AggPanSearch.Web\AggPanSearch.Web.csproj') -c Release -o $stageDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }
if (-not (Test-Path (Join-Path $stageDir 'AggPanSearch.Admin.Web.dll'))) { throw 'missing AggPanSearch.Admin.Web.dll' }

# 2) same post-publish rules as pack-publish-admin.ps1
foreach ($sub in 'Collect','Complaint','Export') {
    $d = Join-Path $stageDir "Resource\$sub"
    if (Test-Path $d) { Remove-Item $d -Recurse -Force -ErrorAction SilentlyContinue; Write-Host "  [clean] $top\Resource\$sub" }
}
if (-not (Test-Path (Join-Path $stageDir 'web.config'))) { throw 'missing web.config (IIS hosting)' }
if (-not (Test-Path (Join-Path $stageDir 'Resource\ModePreview'))) { throw 'missing Resource\ModePreview' }
$rt = Join-Path $stageDir 'runtimes'
if (Test-Path $rt) {
    Get-ChildItem $rt -Directory | Where-Object { $_.Name -notin @('win','win-x64') } | ForEach-Object {
        Remove-Item $_.FullName -Recurse -Force -ErrorAction Stop
        Write-Host "  [slim] removed runtimes\$($_.Name)"
    }
}

# 3) diff maps (skip .gz/.br precompressed copies, same as full pack)
function Get-RelMap([string]$root) {
    $map = @{}
    foreach ($f in Get-ChildItem $root -Recurse -File) {
        if ($f.Extension -in @('.gz','.br')) { continue }
        $map[$f.FullName.Substring($root.Length + 1)] = $f
    }
    return $map
}
$missingBase = -not (Test-Path $baseDir)
if ($missingBase) { Write-Host "  [warn] baseline not found: $baseDir (all files treated as new)" }
$new = Get-RelMap $stageDir
$old = @{}
if (-not $missingBase) { $old = Get-RelMap $baseDir }

$added    = New-Object System.Collections.Generic.List[string]
$modified = New-Object System.Collections.Generic.List[string]
$deleted  = New-Object System.Collections.Generic.List[string]
foreach ($rel in $new.Keys) {
    if (-not $old.ContainsKey($rel)) { $added.Add($rel); continue }
    $a = $new[$rel]; $b = $old[$rel]
    if ($a.Length -ne $b.Length) { $modified.Add($rel); continue }
    if ((Get-FileHash -LiteralPath $a.FullName).Hash -ne (Get-FileHash -LiteralPath $b.FullName).Hash) { $modified.Add($rel) }
}
foreach ($rel in $old.Keys) { if (-not $new.ContainsKey($rel)) { $deleted.Add($rel) } }
$added.Sort(); $modified.Sort(); $deleted.Sort()

# 4) export changed files keeping the relative layout
$stamp  = Get-Date -Format 'yyyyMMdd-HHmmss'
$outDir = Join-Path $publish "$top.Delta-$stamp"
$report = Join-Path $publish "$top.Delta-$stamp.report.txt"
$changed = $added.Count + $modified.Count
foreach ($rel in @($added) + @($modified)) {
    $dst = Join-Path $outDir $rel
    New-Item (Split-Path $dst -Parent) -ItemType Directory -Force | Out-Null
    Copy-Item -LiteralPath $new[$rel].FullName -Destination $dst -Force
}
if ($changed -gt 0) {
    Write-Host "  [delta] $changed file(s): $($added.Count) new, $($modified.Count) modified -> $outDir"
} else {
    Write-Host "  [delta] no added/modified files"
}
if ($deleted.Count -gt 0) { Write-Host "  [delta] $($deleted.Count) file(s) deleted by this release (remove on server manually)" }

# 5) report (kept next to the delta dir, never uploaded into the site root)
$lines = New-Object System.Collections.Generic.List[string]
$lines.Add('AggPanSearch Admin delta report')
$lines.Add("Generated  : $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')")
$lines.Add("Baseline   : $(if ($missingBase) { 'not found (all files new)' } else { $baseDir })")
$lines.Add("Upload dir : $(if ($changed -gt 0) { $outDir } else { 'none (no changes)' })")
$lines.Add("Changed    : $changed ($($added.Count) new / $($modified.Count) modified)")
$lines.Add("Deleted    : $($deleted.Count)")
$lines.Add('')
if ($added.Count -gt 0) { $lines.Add('[Added]'); foreach ($p in $added) { $lines.Add($p) }; $lines.Add('') }
if ($modified.Count -gt 0) { $lines.Add('[Modified]'); foreach ($p in $modified) { $lines.Add($p) }; $lines.Add('') }
if (($added -contains 'web.config') -or ($modified -contains 'web.config')) {
    $lines.Add('[WARN] web.config changed: sync the IIS hosting config on the server manually')
    $lines.Add('')
}
if ($deleted.Count -gt 0) {
    $lines.Add('[Deleted - remove on server]')
    foreach ($p in $deleted) { $lines.Add($p) }
    $lines.Add('')
}
if ($changed -gt 0) { $lines.Add('Upload: overwrite the station root with the files in "Upload dir" (no zip)') }
Set-Content -LiteralPath $report -Value $lines -Encoding UTF8

# 6) refresh baseline (unless -KeepBaseline) so the next run diffs against this release
if ($KeepBaseline) {
    Write-Host "  [keep] baseline untouched: $baseDir (staging: $stageDir)"
} else {
    Remove-Item $baseDir -Recurse -Force -ErrorAction SilentlyContinue
    Move-Item -LiteralPath $stageDir -Destination $baseDir -Force
    Remove-Item $stageRoot -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host "  [baseline] refreshed: $baseDir"
}
Write-Host "Done: $changed changed / $($deleted.Count) deleted (report: $report)"
