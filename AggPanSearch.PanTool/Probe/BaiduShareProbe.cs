using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using static AggPanSearch.PanTool.Probe.ShareProbeHttp;

namespace AggPanSearch.PanTool.Probe;

/// <summary>
/// 百度网盘分享链接有效性探测器（无需百度账号 Cookie）。
/// 协议：有提取码先 POST share/verify 换 BDCLND cookie（errno 0=成功，-9/-12=提取码错误），
/// 再 GET share/list 拉文件列表（errno 0 且列表非空=有效，-7/105/115/117/145=失效）。
/// </summary>
public static class BaiduShareProbe
{
    private static readonly Regex SurlParamRegex = new Regex(@"[?&]surl=([a-zA-Z0-9]+)", RegexOptions.Compiled);

    /// <summary>探测百度网盘分享链接有效性。</summary>
    /// <param name="shareUrl">分享链接（可带 ?surl= 或 /s/ 短链，可含 ?pwd= 提取码）。</param>
    /// <param name="password">提取码（链接自带时优先用链接内的）。</param>
    public static async Task<ShareProbeResult> ProbeAsync(string shareUrl, string password, CancellationToken token)
    {
        var (shareId, shortUrl) = ExtractShareInfo(shareUrl);
        if (shareId.Length == 0 || shortUrl.Length == 0)
        {
            return Result(ShareProbeState.Uncertain, "无法解析分享地址");
        }

        string bdclnd = "";
        if (password.Length > 0)
        {
            var verifyUrl =
                $"https://pan.baidu.com/share/verify?surl={Uri.EscapeDataString(shortUrl)}&pwd={Uri.EscapeDataString(password)}";
            var verifyForm = $"pwd={Uri.EscapeDataString(password)}&vcode=&vcode_str=";
            var verifyHeaders = new Dictionary<string, string> { ["referer"] = shareUrl };
            var verifyResp = await FetchAsync(HttpMethod.Post, verifyUrl, null, verifyForm, verifyHeaders, token).ConfigureAwait(false);
            if (verifyResp.StatusCode == 0)
            {
                return Result(ShareProbeState.Uncertain, verifyResp.Error);
            }
            if (verifyResp.Content.Length == 0)
            {
                return Result(ShareProbeState.Uncertain, "验证失败");
            }
            if (!TryParseJson(verifyResp.Content, out JObject verify))
            {
                return Result(ShareProbeState.Uncertain, "响应解析失败");
            }

            switch (ValueInt(verify["errno"]))
            {
                case 0:
                    bdclnd = ValueStr(verify["randsk"]);
                    break;
                case -9:
                case -12:
                    return Result(ShareProbeState.Locked, "提取码错误或缺失");
                default:
                    return Result(ShareProbeState.Uncertain, Coalesce(ValueStr(verify["errmsg"]), "验证失败"));
            }
        }

        var listUrl =
            $"https://pan.baidu.com/share/list?web=1&page=1&num=20&order=time&desc=1&showempty=0&shorturl={Uri.EscapeDataString(shortUrl)}&root=1&clienttype=0";
        var listHeaders = new Dictionary<string, string>
        {
            ["accept"] = "application/json, text/plain, */*",
            ["referer"] = shareUrl,
        };
        if (bdclnd.Length > 0)
        {
            listHeaders["cookie"] = "BDCLND=" + bdclnd;
        }
        var listResp = await FetchAsync(HttpMethod.Get, listUrl, null, null, listHeaders, token).ConfigureAwait(false);
        if (listResp.StatusCode == 0)
        {
            return Result(ShareProbeState.Uncertain, listResp.Error);
        }
        if (listResp.Content.Length == 0)
        {
            return Result(ShareProbeState.Uncertain, "请求失败");
        }
        if (!TryParseJson(listResp.Content, out JObject list))
        {
            return Result(ShareProbeState.Uncertain, "响应解析失败");
        }

        switch (ValueInt(list["errno"]))
        {
            case 0:
                var fileList = list["list"] as JArray;
                return fileList is { Count: > 0 } ? Result(ShareProbeState.Ok, "链接有效") : Result(ShareProbeState.Bad, "链接失效");
            case -9:
            case -12:
                return Result(ShareProbeState.Locked, "需要提取码");
            case -7:
            case 105:
            case 115:
            case 117:
            case 145:
                return Result(ShareProbeState.Bad, "链接失效");
            default:
                return Result(ShareProbeState.Uncertain, Coalesce(ValueStr(list["errmsg"]), "无法确认链接状态"));
        }
    }

    /// <summary>从链接中解析百度分享码（/s/ 短链 或 /share/init?surl=）。</summary>
    private static (string ShareId, string ShortUrl) ExtractShareInfo(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed))
        {
            return ("", "");
        }
        if (parsed.AbsolutePath.StartsWith("/s/", StringComparison.OrdinalIgnoreCase))
        {
            var shareId = parsed.AbsolutePath.Substring(3);
            var shortUrl = shareId.StartsWith("1") && shareId.Length > 1 ? shareId.Substring(1) : shareId;
            return (shareId, shortUrl);
        }
        if (parsed.AbsolutePath.StartsWith("/share/init", StringComparison.OrdinalIgnoreCase))
        {
            var m = SurlParamRegex.Match(url);
            if (m.Success)
            {
                var sid = m.Groups[1].Value;
                var shortUrl = sid.StartsWith("1") && sid.Length > 1 ? sid.Substring(1) : sid;
                return (sid, shortUrl);
            }
        }
        return ("", "");
    }

    private static ShareProbeResult Result(ShareProbeState state, string summary)
        => new ShareProbeResult { State = state, Summary = summary };
}
