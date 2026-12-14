using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using static AggPanSearch.PanTool.Probe.ShareProbeHttp;

namespace AggPanSearch.PanTool.Probe;

/// <summary>
/// UC 网盘分享链接有效性探测器。
/// 协议：GET 分享页按关键词判定（移动端 UA）；探测器内部校验 Host=drive.uc.cn（防 SSRF，不请求任意用户 URL）。
/// </summary>
public static class UcShareProbe
{
    /// <summary>探测 UC 网盘分享链接有效性。</summary>
    /// <param name="shareUrl">分享链接（Host 必须为 drive.uc.cn）。</param>
    public static async Task<ShareProbeResult> ProbeAsync(string shareUrl, string password, CancellationToken token)
    {
        if (!IsUcHost(shareUrl))
        {
            return Result(ShareProbeState.Uncertain, "无法解析分享地址");
        }

        var headers = new Dictionary<string, string> { ["user-agent"] = MobileUa };
        var resp = await FetchAsync(HttpMethod.Get, shareUrl, null, null, headers, token).ConfigureAwait(false);
        if (resp.StatusCode == 0)
        {
            return Result(ShareProbeState.Uncertain, resp.Error);
        }
        if (resp.StatusCode == 404)
        {
            return Result(ShareProbeState.Bad, "链接失效");
        }

        var page = resp.Content.ToLowerInvariant();
        if (ContainsAny(page, "失效", "不存在", "违规", "删除", "已过期", "被取消"))
        {
            return Result(ShareProbeState.Bad, "链接失效");
        }
        if (ContainsAny(page, "提取码", "访问码", "请输入密码"))
        {
            return Result(ShareProbeState.Locked, "需要提取码");
        }
        if (ContainsAny(page, "文件", "分享", "drive.uc.cn"))
        {
            return Result(ShareProbeState.Ok, "链接有效");
        }
        return Result(ShareProbeState.Uncertain, "无法确认链接状态");
    }

    /// <summary>校验分享链接 Host 为 drive.uc.cn（含子域），拒绝其他主机。</summary>
    private static bool IsUcHost(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed))
        {
            return false;
        }
        var host = parsed.Host;
        return host.Equals("drive.uc.cn", StringComparison.OrdinalIgnoreCase) ||
               host.EndsWith(".drive.uc.cn", StringComparison.OrdinalIgnoreCase);
    }

    private static ShareProbeResult Result(ShareProbeState state, string summary)
        => new ShareProbeResult { State = state, Summary = summary };
}
