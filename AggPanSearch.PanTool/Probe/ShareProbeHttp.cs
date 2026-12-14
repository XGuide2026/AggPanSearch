using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace AggPanSearch.PanTool.Probe;

/// <summary>
/// 网盘分享链接探测共享 HTTP 基础：静态 HttpClient + 统一请求入口 + JSON/文本小工具。
/// 仅请求各平台官方固定域名（各探测器自行拼装目标 URL），杜绝 SSRF。
/// </summary>
public static class ShareProbeHttp
{
    /// <summary>移动端 UA（UC 分享页探测用）。</summary>
    public const string MobileUa =
        "Mozilla/5.0 (Linux; Android 10; Mobile) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36";

    /// <summary>桌面端 UA（默认请求头）。</summary>
    public const string Chrome124Ua =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36";

    private static readonly HttpClient Client = CreateClient();

    /// <summary>统一探测请求结果。</summary>
    public readonly struct HttpResult
    {
        public int StatusCode { get; init; }
        public string Content { get; init; }
        public string Error { get; init; }
    }

    private static HttpClient CreateClient()
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
            AllowAutoRedirect = true,
            MaxConnectionsPerServer = 16,
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
        };
        var client = new HttpClient(handler)
        {
            // 全局单请求超时 15s，覆盖各平台 8~12s 的探测预算，失败不进缓存
            Timeout = TimeSpan.FromSeconds(15),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(Chrome124Ua);
        return client;
    }

    /// <summary>
    /// 统一探测请求入口：仅请求平台官方固定域名；失败返回 StatusCode=0 + Error。
    /// </summary>
    public static async Task<HttpResult> FetchAsync(HttpMethod method, string url, string jsonBody, string formBody,
        IReadOnlyDictionary<string, string> headers, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(method, url);
            if (jsonBody != null)
            {
                request.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
            }
            else if (formBody != null)
            {
                request.Content = new StringContent(formBody, Encoding.UTF8, "application/x-www-form-urlencoded");
            }
            if (headers != null)
            {
                foreach (var (k, v) in headers)
                {
                    request.Headers.TryAddWithoutValidation(k, v);
                }
            }

            using var resp = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            var bytes = await ReadLimitedAsync(resp.Content, 1_000_000, ct).ConfigureAwait(false);
            return new HttpResult { StatusCode = (int)resp.StatusCode, Content = Encoding.UTF8.GetString(bytes) };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new HttpResult { StatusCode = 0, Content = "", Error = "请求超时" };
        }
        catch (Exception ex)
        {
            return new HttpResult { StatusCode = 0, Content = "", Error = ex.Message };
        }
    }

    private static async Task<byte[]> ReadLimitedAsync(HttpContent content, int maxBytes, CancellationToken ct)
    {
        using var stream = await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var ms = new MemoryStream(Math.Min(maxBytes, 81920));
        var buffer = new byte[81920];
        var total = 0;
        while (total < maxBytes)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }
            total += read;
            await ms.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
        }
        return ms.ToArray();
    }

    /// <summary>尝试解析 JSON 对象。</summary>
    public static bool TryParseJson(string content, out JObject body)
    {
        try
        {
            body = JObject.Parse(content);
            return true;
        }
        catch (Exception)
        {
            body = null;
            return false;
        }
    }

    /// <summary>取 token 的 int 值（null/无法转换按 0）。</summary>
    public static int ValueInt(JToken token) => (int?)token ?? 0;

    /// <summary>取 token 的字符串值（null 按空串）。</summary>
    public static string ValueStr(JToken token) => token?.ToString() ?? "";

    /// <summary>依次取第一个非空字符串。</summary>
    public static string Coalesce(params string[] values)
    {
        foreach (var v in values)
        {
            if (!string.IsNullOrWhiteSpace(v))
            {
                return v;
            }
        }
        return "";
    }

    /// <summary>内容是否包含任一关键词（忽略大小写）。</summary>
    public static bool ContainsAny(string content, params string[] keywords)
    {
        foreach (var k in keywords)
        {
            if (content.Contains(k, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>计算输入字符串的 MD5 十六进制（小写）。</summary>
    public static string Md5Hex(string input)
    {
        var bytes = MD5.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexStringLower(bytes);
    }
}
