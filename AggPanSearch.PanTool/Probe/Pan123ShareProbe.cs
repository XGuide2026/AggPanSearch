using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using static AggPanSearch.PanTool.Probe.ShareProbeHttp;

namespace AggPanSearch.PanTool.Probe;

/// <summary>
/// 123 网盘分享链接有效性探测器。
/// 协议：GET www.123pan.com/api/share/info?shareKey=...；code=0=有效，data.HasPwd=需提取码，
/// HTTP 403 多为反爬拦截，视为有效。
/// </summary>
public static class Pan123ShareProbe
{
    /// <summary>探测 123 网盘分享链接有效性。</summary>
    /// <param name="shareUrl">分享链接（最后一段路径为 shareKey）。</param>
    public static async Task<ShareProbeResult> ProbeAsync(string shareUrl, string password, CancellationToken token)
    {
        var shareKey = LastPathSegment(shareUrl);
        if (shareKey.Length == 0)
        {
            return Result(ShareProbeState.Uncertain, "无法解析分享地址");
        }

        var apiUrl = $"https://www.123pan.com/api/share/info?shareKey={Uri.EscapeDataString(shareKey)}";
        var resp = await FetchAsync(HttpMethod.Get, apiUrl, null, null, null, token).ConfigureAwait(false);
        if (resp.StatusCode == 0)
        {
            return Result(ShareProbeState.Uncertain, resp.Error);
        }
        if (resp.StatusCode == 403)
        {
            return Result(ShareProbeState.Ok, "链接有效");
        }
        if (resp.Content.Length == 0)
        {
            return Result(ShareProbeState.Uncertain, "响应解析失败");
        }
        if (!TryParseJson(resp.Content, out JObject body))
        {
            return Result(ShareProbeState.Uncertain, "响应解析失败");
        }

        if (ValueInt(body["code"]) == 0)
        {
            return Result(ShareProbeState.Ok, "链接有效");
        }
        if ((bool?)body["data"]?["HasPwd"] ?? false)
        {
            return Result(ShareProbeState.Locked, "需要提取码");
        }
        var msg = ValueStr(body["message"]);
        return Result(ShareProbeState.Bad, msg.Length > 0 ? msg : "链接失效");
    }

    private static string LastPathSegment(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed))
        {
            return "";
        }
        var path = parsed.AbsolutePath.Trim('/');
        if (path.Length == 0)
        {
            return "";
        }
        var parts = path.Split('/');
        return parts[^1];
    }

    private static ShareProbeResult Result(ShareProbeState state, string summary)
        => new ShareProbeResult { State = state, Summary = summary };
}
