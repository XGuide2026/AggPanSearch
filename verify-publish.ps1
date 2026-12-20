$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$repo = $PSScriptRoot
$zip  = Join-Path $repo 'Publish\Publish.Admin.zip'

# 1) zip 存在性
if (-not (Test-Path $zip)) { throw "zip not found: $zip" }
$item = Get-Item $zip
Write-Host "zip exists, size = $([math]::Round($item.Length / 1MB, 1)) MB"

# 2) 从 zip 内提取 category.css，校验本次 CSS 改动内容
$z = [System.IO.Compression.ZipFile]::OpenRead($zip)
try {
    Write-Host "total entries = $($z.Entries.Count)"
    $entry = $z.Entries | Where-Object { $_.FullName -like '*category.css' } | Select-Object -First 1
    if (-not $entry) { throw 'category.css not found in zip' }
    $sr = New-Object System.IO.StreamReader($entry.Open())
    $css = $sr.ReadToEnd()
    $sr.Dispose()
    Write-Host "category.css from zip: $($entry.FullName), bytes=$($entry.Length)"
    foreach ($s in @('grid-template-columns: repeat(3, minmax(0, 1fr))', 'padding: 6px 8px')) {
        $esc = [System.Text.RegularExpressions.Regex]::Escape($s)
        if ($css -match $esc) { Write-Host "  [css OK] $s" } else { Write-Host "  [css MISSING] $s" }
    }
} finally {
    $z.Dispose()
}

# 3) Razor 视图 Release 预编译进 DLL，UTF-16 扫描确认版本号字符串
$dll = Join-Path $repo 'Publish\Admin\AggPanSearch.Admin.Web.dll'
if (Test-Path $dll) {
    $bytes = [System.IO.File]::ReadAllBytes($dll)
    $u16   = [System.Text.Encoding]::Unicode.GetString($bytes)
    foreach ($s in @('20261220b', 'category.css')) {
        if ($u16.Contains($s)) { Write-Host "[dll] found '$s' in AggPanSearch.Admin.Web.dll" }
        else { Write-Host "[dll] NOT found '$s' in AggPanSearch.Admin.Web.dll" }
    }
} else {
    Write-Host "[dll] AggPanSearch.Admin.Web.dll not found"
}
