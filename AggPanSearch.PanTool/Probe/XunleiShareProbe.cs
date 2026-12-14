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
/// 迅雷网盘分享链接有效性探测器。
/// 协议：可选 POST xluser-ssl.xunlei.com/v1/shield/captcha/init（MD5 签名链）取 x-captcha-token，
/// 再 GET api-pan.xunlei.com/drive/v1/share 查询分享状态（share_status=OK/有分享名/文件数&gt;0=有效）。
/// </summary>
public static class XunleiShareProbe
{
    private static readonly Regex ShareRegex = new Regex(@"pan\.xunlei\.com/s/([^?/#]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // ---- captcha 签名参数（与 pansou 保持一致） ----
    private const string ClientId = "ZUBzD9J_XPXfn7f7";
    private const string DeviceId = "5505bd0cab8c9469b98e5891d9fb3e0d";
    private const string ClientVersion = "1.10.0.2633";
    private const string PackageName = "com.xunlei.browser";
    private static readonly string[] SignatureSeeds =
    {
        "uWRwO7gPfdPB/0NfPtfQO+71",
        "F93x+qPluYy6jdgNpq+lwdH1ap6WOM+nfz8/V",
        "0HbpxvpXFsBK5CoTKam",
        "dQhzbhzFRcawnsZqRETT9AuPAJ+wTQso82mRv",
        "SAH98AmLZLRa6DB2u68sGhyiDh15guJpXhBzI",
        "unqfo7Z64Rie9RNHMOB",
        "7yxUdFADp3DOBvXdz0DPuKNVT35wqa5z0DEyEvf",
        "RBG",
        "ThTWPG5eC0UBqlbQ+04nZAptqGCdpv9o55A",
    };

    /// <summary>探测迅雷网盘分享链接有效性。</summary>
    /// <param name="shareUrl">分享链接（pan.xunlei.com/s/分享码，可带 ?pwd= 提取码）。</param>
    /// <param name="password">提取码（链接自带时优先用链接内的）。</param>
    public static async Task<ShareProbeResult> ProbeAsync(string shareUrl, string password, CancellationToken token)
    {
        var m = ShareRegex.Match(shareUrl);
        if (!m.Success)
        {
            return Result(ShareProbeState.Uncertain, "无法解析分享地址");
        }
        var shareId = m.Groups[1].Value;

        var captchaToken = await FetchCaptchaTokenAsync(token).ConfigureAwait(false);

        var apiUrl =
            $"https://api-pan.xunlei.com/drive/v1/share?share_id={Uri.EscapeDataString(shareId)}&pass_code={Uri.EscapeDataString(password)}&limit=100&pass_code_token=&page_token=&thumbnail_size=SIZE_SMALL";
        var headers = new Dictionary<string, string>
        {
            ["accept"] = "*/*",
            ["origin"] = "https://pan.xunlei.com",
            ["referer"] = "https://pan.xunlei.com/",
            ["user-agent"] = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36",
            ["x-client-id"] = ClientId,
            ["x-device-id"] = DeviceId,
        };
        if (captchaToken.Length > 0)
        {
            headers["x-captcha-token"] = captchaToken;
        }
        var resp = await FetchAsync(HttpMethod.Get, apiUrl, null, null, headers, token).ConfigureAwait(false);
        if (resp.StatusCode == 0)
        {
            return Result(ShareProbeState.Uncertain, resp.Error);
        }
        if (resp.StatusCode == 404 || resp.StatusCode == 403)
        {
            return Result(ShareProbeState.Bad, "链接失效");
        }
        if (resp.Content.Length == 0)
        {
            return Result(ShareProbeState.Uncertain, "响应解析失败");
        }
        if (!TryParseJson(resp.Content, out JObject body))
        {
            return Result(ShareProbeState.Uncertain, "响应解析失败");
        }

        var shareStatus = ValueStr(body["share_status"]);
        var error = ValueStr(body["error"]);
        var errorMsg = ValueStr(body["error_description"]);
        var shareStatusText = ValueStr(body["share_status_text"]);

        if (shareStatus.Equals("OK", StringComparison.OrdinalIgnoreCase) ||
            ValueStr(body["share_name"]).Length > 0 ||
            ValueInt(body["file_count"]) > 0 ||
            ValueStr(body["share_id"]).Length > 0)
        {
            return Result(ShareProbeState.Ok, "链接有效");
        }
        if (ContainsAny(error, "pass_code") || ContainsAny(errorMsg, "pass_code", "提取码", "密码") ||
            ContainsAny(shareStatus, "pass_code") || ContainsAny(shareStatusText, "pass_code", "提取码", "密码"))
        {
            return Result(ShareProbeState.Locked, Coalesce(errorMsg, shareStatusText, "需要提取码"));
        }
        if (shareStatus.Length > 0)
        {
            return Result(ShareProbeState.Bad, Coalesce(shareStatusText, $"分享状态: {shareStatus}"));
        }
        if (ValueInt(body["error_code"]) != 0)
        {
            if (ContainsAny(errorMsg, "参数错误", "share_status", "不存在", "失效", "过期", "not found"))
            {
                return Result(ShareProbeState.Bad, Coalesce(errorMsg, "链接失效"));
            }
            return Result(ShareProbeState.Uncertain, Coalesce(errorMsg, error, "无法确认链接状态"));
        }
        return Result(ShareProbeState.Uncertain, "无法确认链接状态");
    }

    /// <summary>迅雷 captcha token（失败静默降级：不带 token 直接探测）。</summary>
    private static async Task<string> FetchCaptchaTokenAsync(CancellationToken token)
    {
        try
        {
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
            var signature = BuildCaptchaSignature(ClientId, ClientVersion, PackageName, DeviceId, timestamp);
            var payload = new JObject
            {
                ["action"] = "get:/drive/v1/share",
                ["captcha_token"] = "",
                ["client_id"] = ClientId,
                ["device_id"] = DeviceId,
                ["meta"] = new JObject
                {
                    ["timestamp"] = timestamp,
                    ["captcha_sign"] = signature,
                    ["client_version"] = ClientVersion,
                    ["package_name"] = PackageName,
                },
                ["redirect_uri"] = "xlaccsdk01://xunlei.com/callback?state=harbor",
            };
            var headers = new Dictionary<string, string>
            {
                ["accept"] = "application/json;charset=UTF-8",
                ["x-device-id"] = DeviceId,
                ["x-client-id"] = ClientId,
                ["x-client-version"] = ClientVersion,
            };
            var resp = await FetchAsync(HttpMethod.Post, "https://xluser-ssl.xunlei.com/v1/shield/captcha/init",
                payload.ToString(), null, headers, token).ConfigureAwait(false);
            if (resp.StatusCode == 0 || resp.Content.Length == 0)
            {
                return "";
            }
            var body = JObject.Parse(resp.Content);
            // 返回了验证 URL 说明需过二次验证，此时不携带 token 直接探测
            if (ValueStr(body["url"]).Length > 0)
            {
                return "";
            }
            return ValueStr(body["captcha_token"]);
        }
        catch (Exception)
        {
            return "";
        }
    }

    private static string BuildCaptchaSignature(string clientId, string clientVersion,
        string packageName, string deviceId, string timestamp)
    {
        string content = clientId + clientVersion + packageName + deviceId + timestamp;
        foreach (var seed in SignatureSeeds)
        {
            content = Md5Hex(content + seed);
        }
        return "1." + content;
    }

    private static ShareProbeResult Result(ShareProbeState state, string summary)
        => new ShareProbeResult { State = state, Summary = summary };
}
