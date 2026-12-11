$paths = @(
    "e:/Quark/AggPanSearch/Publish/Admin/wwwroot/aggpansearch/css/aggpansearch-admin.css"
)
foreach ($path in $paths) {
    $content = [System.IO.File]::ReadAllText($path)
    Write-Output ("FILE: " + $path + " LEN=" + $content.Length)
    $idx = 0
    $count = 0
    while (($idx = $content.IndexOf("container-div", $idx)) -ge 0) {
        $count++
        $start = [Math]::Max(0, $idx - 40)
        $len = [Math]::Min(160, $content.Length - $start)
        Write-Output ("--- match " + $count + " at " + $idx + " ---")
        Write-Output ($content.Substring($start, $len))
        $idx += 16
    }
    Write-Output ("TOTAL container-div: " + $count)
    $idx2 = $content.IndexOf("padding")
    Write-Output ("first padding at " + $idx2)
}