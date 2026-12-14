using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using static AggPanSearch.PanTool.Probe.ShareProbeHttp;

namespace AggPanSearch.PanTool.Probe;

/// <summary>
/// 天翼云盘分享链接有效性探测器。
/// 协议：GET cloud.189.cn/api/open/share/getShareInfoByCodeV2.action（shareCode 参数），
/// 访问码以「（访问码：xxx）」拼入 shareCode；响应为 XML/JSON，shareId&gt;0 或文件名非空或 needAccessCode=1 即视为有效。
/// </summary>
public static class TianyiShareProbe
{
    private static readonly Regex ShareIdRegex = new Regex(@"<shareId>\s*(\d+)\s*</shareId>", RegexOptions.Compiled);
    private static readonly Regex NeedCodeRegex = new Regex(@"<needAccessCode>\s*(\d+)\s*</needAccessCode>", RegexOptions.Compiled);
    private static readonly Regex FileNameRegex = new Regex(@"<fileName>\s*([^<]+?)\s*</fileName>", RegexOptions.Compiled);

    /// <summary>探测天翼云盘分享链接有效性。</summary>
    /// <param name="shareUrl">分享链接（可带 ?code= 编码访问码或 /t/ 分享码）。</param>
    /// <param name="password">访问码。</param>
    public static async Task<ShareProbeResult> ProbeAsync(string shareUrl, string password, CancellationToken token)
    {
        var shareCode = ExtractShareCode(shareUrl);
        if (shareCode.Length == 0)
        {
            return Result(ShareProbeState.Uncertain, "无法解析分享地址");
        }

        // 天翼访问码需以「（访问码：xxxx）」形式拼进 shareCode 参数
        var shareCodeParam = shareCode;
        if (password.Length > 0)
        {
            shareCodeParam = $"{shareCode}（访问码：{password}）";
        }

        var noCache = DateTime.Now.Ticks.ToString();
        var apiUrl =
            $"https://cloud.189.cn/api/open/share/getShareInfoByCodeV2.action?noCache={noCache}&shareCode={Uri.EscapeDataString(shareCodeParam)}";
        var headers = new Dictionary<string, string>
        {
            ["referer"] = shareUrl,
            ["sign-type"] = "1",
        };
        var resp = await FetchAsync(HttpMethod.Get, apiUrl, null, null, headers, token).ConfigureAwait(false);
        if (resp.StatusCode == 0)
        {
            return Result(ShareProbeState.Uncertain, resp.Error);
        }
        if (resp.Content.Length == 0)
        {
            return Result(ShareProbeState.Uncertain, "请求失败");
        }

        // 优先解析天翼的 XML 响应（shareVO / error），兼容 JSON 响应
        var content = resp.Content;
        var shareIdM = ShareIdRegex.Match(content);
        var fileNameM = FileNameRegex.Match(content);
        var needCodeM = NeedCodeRegex.Match(content);

        if ((long.TryParse(shareIdM.Groups[1].Value, out var shareId) && shareId > 0) ||
            (fileNameM.Success && !string.IsNullOrWhiteSpace(fileNameM.Groups[1].Value)) ||
            (needCodeM.Success && needCodeM.Groups[1].Value == "1"))
        {
            return Result(ShareProbeState.Ok, "链接有效");
        }

        var lower = content.ToLowerInvariant();
        if (ContainsAny(lower, "accesscode", "needaccesscode", "访问码", "提取码", "密码"))
        {
            return Result(ShareProbeState.Locked, "需要访问码");
        }

        foreach (var err in new[] { "ShareInfoNotFound", "ShareNotFound", "FileNotFound", "ShareExpiredError", "ShareAuditNotPass", "FolderNotFound" })
        {
            if (content.Contains(err, StringComparison.OrdinalIgnoreCase))
            {
                return Result(ShareProbeState.Bad, MapError(err));
            }
        }
        if (ContainsAny(lower, "不存在", "失效", "取消", "过期"))
        {
            return Result(ShareProbeState.Bad, "链接失效");
        }
        return Result(ShareProbeState.Uncertain, "无法确认链接状态");
    }

    /// <summary>从链接提取天翼分享码（?code= 参数或 /t/ 路径段）。</summary>
    private static string ExtractShareCode(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed))
        {
            return "";
        }
        var qIndex = url.IndexOf('?');
        if (qIndex >= 0)
        {
            var m = Regex.Match(url.Substring(qIndex + 1), @"(?:^|[?&])code=([^&#]+)");
            if (m.Success)
            {
                return Uri.UnescapeDataString(m.Groups[1].Value);
            }
        }
        if (parsed.AbsolutePath.StartsWith("/t/", StringComparison.OrdinalIgnoreCase))
        {
            var sc = parsed.AbsolutePath.Substring(3);
            var slash = sc.IndexOf('/');
            return slash >= 0 ? sc.Substring(0, slash) : sc;
        }
        return "";
    }

    private static string MapError(string code) => code switch
    {
        "ShareInfoNotFound" => "分享信息不存在",
        "ShareNotFound" => "分享链接不存在",
        "FileNotFound" => "分享文件不存在",
        "ShareExpiredError" => "分享链接已过期",
        "ShareAuditNotPass" => "分享因审核未通过已失效",
        "FolderNotFound" => "分享文件夹不存在",
        _ => "链接失效",
    };

    private static ShareProbeResult Result(ShareProbeState state, string summary)
        => new ShareProbeResult { State = state, Summary = summary };
}
