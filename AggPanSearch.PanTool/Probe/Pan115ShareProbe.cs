using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using static AggPanSearch.PanTool.Probe.ShareProbeHttp;

namespace AggPanSearch.PanTool.Probe;

/// <summary>
/// 115 网盘分享链接有效性探测器。
/// 协议：无提取码直接判锁定；有密码 GET 115cdn.com/webapi/share/snap?share_code=...&amp;receive_code=...，
/// state+errno=0 且有文件/share_state=1 即有效。
/// </summary>
public static class Pan115ShareProbe
{
    /// <summary>探测 115 网盘分享链接有效性。</summary>
    /// <param name="shareUrl">分享链接（最后一段路径为 share_code）。</param>
    /// <param name="password">提取码（必填，缺失直接判需提取码）。</param>
    public static async Task<ShareProbeResult> ProbeAsync(string shareUrl, string password, CancellationToken token)
    {
        var shareCode = LastPathSegment(shareUrl);
        if (shareCode.Length == 0)
        {
            return Result(ShareProbeState.Uncertain, "无法解析分享地址");
        }
        if (password.Length == 0)
        {
            return Result(ShareProbeState.Locked, "115 需要提取码");
        }

        var apiUrl =
            $"https://115cdn.com/webapi/share/snap?share_code={Uri.EscapeDataString(shareCode)}&offset=0&limit=20&receive_code={Uri.EscapeDataString(password)}&cid=";
        var headers = new Dictionary<string, string>
        {
            ["priority"] = "u=1, i",
            ["referer"] = $"https://115cdn.com/s/{shareCode}?password={password}&",
            ["x-requested-with"] = "XMLHttpRequest",
        };
        var resp = await FetchAsync(HttpMethod.Get, apiUrl, null, null, headers, token).ConfigureAwait(false);
        if (resp.StatusCode == 0)
        {
            return Result(ShareProbeState.Uncertain, resp.Error);
        }
        if (resp.Content.Length == 0)
        {
            return Result(ShareProbeState.Uncertain, "响应解析失败");
        }
        if (!TryParseJson(resp.Content, out JObject body))
        {
            return Result(ShareProbeState.Uncertain, "响应解析失败");
        }

        bool state = (bool?)body["state"] ?? false;
        var error = ValueStr(body["error"]);
        int errno = ValueInt(body["errno"]);

        if (state && errno == 0)
        {
            int shareState = ValueInt(body["data"]?["share_state"]);
            if (shareState == 0)
            {
                shareState = ValueInt(body["data"]?["shareinfo"]?["share_state"]);
            }
            var reason = ValueStr(body["data"]?["shareinfo"]?["forbid_reason"]).Trim();
            if (reason.Length == 0 && (shareState == 0 || shareState == 1))
            {
                var dataList = body["data"]?["list"] as JArray;
                if (shareState == 1 || (dataList != null && dataList.Count > 0) ||
                    ValueInt(body["data"]?["count"]) > 0 ||
                    ValueStr(body["data"]?["shareinfo"]?["snap_id"]).Length > 0 ||
                    ValueStr(body["data"]?["shareinfo"]?["share_title"]).Length > 0)
                {
                    return Result(ShareProbeState.Ok, "链接有效");
                }
            }
            if (reason.Length == 0)
            {
                reason = $"链接状态异常(share_state={shareState})";
            }
            if (ContainsAny(reason, "密码", "提取码"))
            {
                return Result(ShareProbeState.Locked, reason);
            }
            return Result(ShareProbeState.Bad, reason);
        }

        if (ContainsAny(error, "密码", "提取码", "receive_code"))
        {
            return Result(ShareProbeState.Locked, Coalesce(error, "需要提取码"));
        }
        if (ContainsAny(error, "参数错误", "不存在", "失效", "share_code", "forbid", "forbidden", "违规", "删除", "取消"))
        {
            return Result(ShareProbeState.Bad, Coalesce(error, "链接失效"));
        }
        return error.Length > 0 ? Result(ShareProbeState.Bad, error) : Result(ShareProbeState.Uncertain, "无法确认链接状态");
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
