using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using static AggPanSearch.PanTool.Probe.ShareProbeHttp;

namespace AggPanSearch.PanTool.Probe;

/// <summary>
/// 阿里云盘分享链接有效性探测器（匿名共享信息接口）。
/// 协议：POST api.aliyundrive.com/.../get_share_by_anonymous?share_id=...，
/// file_count&gt;0 或分享名非空即有效；code 含 sharelink/notfound/cancelled/forbidden/expired=失效。
/// </summary>
public static class AliyunShareProbe
{
    /// <summary>探测阿里云盘分享链接有效性。</summary>
    /// <param name="shareUrl">分享链接（最后一段路径为 share_id）。</param>
    public static async Task<ShareProbeResult> ProbeAsync(string shareUrl, string password, CancellationToken token)
    {
        var shareId = LastPathSegment(shareUrl);
        if (shareId.Length == 0)
        {
            return Result(ShareProbeState.Uncertain, "无法解析分享地址");
        }

        var payload = new JObject { ["share_id"] = shareId };
        var headers = new Dictionary<string, string>
        {
            ["content-type"] = "application/json",
            ["origin"] = "https://www.alipan.com",
            ["referer"] = "https://www.alipan.com/",
            ["x-canary"] = "client=web,app=share,version=v2.3.1",
        };
        var resp = await FetchAsync(HttpMethod.Post,
            "https://api.aliyundrive.com/adrive/v3/share_link/get_share_by_anonymous?share_id=" + Uri.EscapeDataString(shareId),
            payload.ToString(), null, headers, token).ConfigureAwait(false);
        if (resp.StatusCode == 0)
        {
            return Result(ShareProbeState.Uncertain, resp.Error);
        }
        if (resp.Content.Length == 0)
        {
            return Result(ShareProbeState.Uncertain, "请求失败");
        }
        if (!TryParseJson(resp.Content, out JObject body))
        {
            return Result(ShareProbeState.Uncertain, "响应解析失败");
        }

        var code = ValueStr(body["code"]);
        if (code.Length > 0)
        {
            var codeLower = code.ToLowerInvariant();
            var message = Coalesce(ValueStr(body["message"]), code);
            if (codeLower.Contains("sharelink"))
            {
                return Result(ShareProbeState.Bad, message);
            }
            if (ContainsAny(codeLower, "notfound", "cancelled", "canceled", "forbidden", "expired"))
            {
                return Result(ShareProbeState.Bad, message);
            }
            if (ContainsAny(codeLower, "exceed", "frequency", "limit"))
            {
                return Result(ShareProbeState.Uncertain, message);
            }
            return Result(ShareProbeState.Uncertain, message);
        }

        var fileCount = (int?)body["file_count"] ?? 0;
        var shareName = ValueStr(body["share_name"]);
        if (fileCount == 0 && shareName.Length == 0)
        {
            return Result(ShareProbeState.Bad, "分享内容为空(file_count=0)");
        }

        var shareStatus = ValueStr(body["share_status"]).ToLowerInvariant();
        if (shareStatus.Length > 0 && shareStatus != "enabled" && shareStatus != "normal")
        {
            if (ContainsAny(shareStatus, "forbidden", "cancel", "expired", "illegal", "invalid", "disabled"))
            {
                return Result(ShareProbeState.Bad, Coalesce(ValueStr(body["message"]), "链接失效"));
            }
        }

        if (shareName.Length > 0 || ValueStr(body["share_title"]).Length > 0 || fileCount > 0)
        {
            return Result(ShareProbeState.Ok, "链接有效");
        }
        return Result(ShareProbeState.Uncertain, Coalesce(ValueStr(body["message"]), "无法确认链接状态"));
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
