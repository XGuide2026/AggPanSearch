$paths = @(
  "e:/Quark/AggPanSearch/AggPanSearch.Web/AggPanSearch.Web/Areas/PanManage/Views/PanConf/PanConfIndex.cshtml",
  "e:/Quark/AggPanSearch/AggPanSearch.Web/AggPanSearch.Web/Areas/PanManage/Views/PanConf/PanConfList.cshtml",
  "e:/Quark/AggPanSearch/AggPanSearch.Web/AggPanSearch.Web/Areas/PanManage/Views/PanSearchLog/PanSearchLogIndex.cshtml",
  "e:/Quark/AggPanSearch/AggPanSearch.Web/AggPanSearch.Web/Areas/PanManage/Views/PanCopyrightComplaint/PanCopyrightComplaintIndex.cshtml",
  "e:/Quark/AggPanSearch/AggPanSearch.Web/AggPanSearch.Web/Areas/PanManage/Views/PanInviteSearch/PanInviteSearchIndex.cshtml",
  "e:/Quark/AggPanSearch/AggPanSearch.Web/AggPanSearch.Web/Areas/PanManage/Views/PanSourceCategory/PanSourceCategoryIndex.cshtml",
  "e:/Quark/AggPanSearch/AggPanSearch.Web/AggPanSearch.Web/Views/Shared/_Index.cshtml",
  "e:/Quark/AggPanSearch/AggPanSearch.Web/AggPanSearch.Web/wwwroot/aggpansearch/css/aggpansearch-admin.css",
  "e:/Quark/AggPanSearch/Publish/Admin/AggPanSearch.Admin.Web.dll",
  "e:/Quark/AggPanSearch/Publish/Admin/wwwroot/aggpansearch/css/aggpansearch-admin.css",
  "e:/Quark/AggPanSearch/AggPanSearch.Web/AggPanSearch.Web/bin/Debug/net10.0/AggPanSearch.Web.dll"
)
foreach ($p in $paths) {
  if (Test-Path $p) {
    $item = Get-Item $p
    Write-Output ($item.LastWriteTime.ToString("yyyy-MM-dd HH:mm") + "  " + $p)
  } else {
    Write-Output ("MISSING  " + $p)
  }
}
Write-Output "----- Publish/Admin top -----"
Get-ChildItem "e:/Quark/AggPanSearch/Publish/Admin" | Select-Object -ExpandProperty Name