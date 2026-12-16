using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AggPanSearch.Util;

namespace AggPanSearch.Business.PanManage
{
    /// <summary>
    /// 描 述：tg.bd.cn 团队下级查询服务（HttpClient 直连，不依赖任何浏览器）。
    /// 携带 appsettings（RtbApi:Cookie / RtbApi:Authorization）先 GET 站点首页完成 WAF 会话
    /// （把响应 Set-Cookie 合并进 Cookie 串，刷新 acw_tc 等时效性 Cookie），
    /// 再 POST /api/user/g_team_user_list 取团队名单。
    /// 全局 SemaphoreSlim（1,1）串行化，避免同一账号并发请求触发风控。
    /// </summary>
    public static class TeamSearchService
    {
        public const string ErrorNoCookie = "未配置 tg 接口 Cookie，请在 appsettings 的 RtbApi:Cookie 填写";
        public const string ErrorNoToken = "未配置鉴权 Token，请在后台「下级查询接口」的鉴权 Token 填入（取自已登录浏览器的 Authorization 头）";
        public const string ErrorTimeout = "查询超时";
        public const string ErrorEmpty = "接口返回内容为空";
        public const string ErrorNonJson = "接口返回非 JSON（可能被站点安全校验拦截，请更新 Cookie）";

        /// <summary>整个查询（首页握手 + 调接口）的最长耗时时长。</summary>
        private static readonly TimeSpan QueryTotalTimeout = TimeSpan.FromSeconds(40);

        private const string SiteOrigin = "https://tg.bd.cn";
        private const string DefaultUserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";

        private static readonly SemaphoreSlim QueryLock = new SemaphoreSlim(1, 1);
        private static readonly HttpClient Http = CreateHttpClient();

        /// <summary>
        /// 查询某手机号的团队下级成员列表。
        /// 返回的 TeamSearchResult：Ok=true 表示接口返回 code=1；
        /// Ok=false 时 Error 为可直接展示给用户的中文原因（不泄露 Cookie / Token）。
        /// </summary>
        public static Task<TeamSearchResult> QueryAsync(string keywords)
        {
            return QueryCoreAsync(keywords, null, null);
        }

        /// <summary>
        /// 测试 Cookie / Token 是否有效：用指定凭证（为空则用当前生效配置）实际调用一次下级查询接口。
        /// keywords 传空，只关心接口是否返回 code=1；Cookie 失效 / Token 过期时接口通常返回 code!=1 并给出提示。
        /// </summary>
        public static Task<TeamSearchResult> VerifyAsync(string cookieHeader, string token)
        {
            return QueryCoreAsync(string.Empty, cookieHeader, token);
        }

        private static async Task<TeamSearchResult> QueryCoreAsync(string keywords, string cookieOverride, string tokenOverride)
        {
            var result = new TeamSearchResult();
            using (var cts = new CancellationTokenSource(QueryTotalTimeout))
            {
                try
                {
                    await QueryLock.WaitAsync(cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    result.Error = ErrorTimeout;
                    return result;
                }

                try
                {
                    cts.Token.ThrowIfCancellationRequested();

                    // Cookie / Token 允许调用方覆盖（后台「测试连接」用表单里尚未保存的值）；为空则用当前生效配置
                    string cookieHeader = string.IsNullOrWhiteSpace(cookieOverride)
                        ? (GlobalContext.Configuration["RtbApi:Cookie"] ?? string.Empty)
                        : cookieOverride.Trim();
                    string token = (string.IsNullOrWhiteSpace(tokenOverride)
                        ? (GlobalContext.Configuration["RtbApi:Authorization"] ?? string.Empty)
                        : tokenOverride).Trim();
                    if (token.Length > 0 && !token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                    {
                        token = "Bearer " + token;
                    }
                    string apiUrl = (GlobalContext.Configuration["RtbApi:ApiUrl"] ?? string.Empty).Trim();
                    if (string.IsNullOrWhiteSpace(apiUrl))
                    {
                        apiUrl = "https://tg.bd.cn/api/user/g_team_user_list";
                    }
                    apiUrl += (apiUrl.Contains('?') ? "&" : "?") + "_t=" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

                    string userAgent = (GlobalContext.Configuration["RtbApi:UserAgent"] ?? string.Empty).Trim();
                    if (userAgent.Length == 0)
                    {
                        userAgent = DefaultUserAgent;
                    }

                    if (ParseCookies(cookieHeader).Count == 0)
                    {
                        result.Error = ErrorNoCookie;
                        return result;
                    }
                    // 该接口鉴权只认 Authorization: Bearer <token>（Cookie 仅用于过 WAF 会话），Token 为空时提前给出明确提示，
                    // 否则服务端会返回"登录状态已过期，请刷新登录态"，容易被误判成 Cookie 失效。
                    if (token.Length == 0)
                    {
                        result.Error = ErrorNoToken;
                        return result;
                    }

                    // 1) GET 首页完成 WAF 会话，并把响应 Set-Cookie 合并进 Cookie 串（刷新 acw_tc 等时效 Token）
                    using (var homeReq = new HttpRequestMessage(HttpMethod.Get, SiteOrigin + "/"))
                    {
                        homeReq.Headers.TryAddWithoutValidation("User-Agent", userAgent);
                        homeReq.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
                        homeReq.Headers.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9");
                        homeReq.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
                        using (HttpResponseMessage homeResp = await Http.SendAsync(homeReq, cts.Token).ConfigureAwait(false))
                        {
                            cookieHeader = MergeSetCookies(cookieHeader, homeResp);
                            await homeResp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
                        }
                    }

                    cts.Token.ThrowIfCancellationRequested();

                    // 2) 与网页一致的 POST 表单参数（keywords 为手机号）
                    var form = new Dictionary<string, string>
                    {
                        ["keywords"] = keywords ?? string.Empty,
                        ["start_date"] = string.Empty,
                        ["end_date"] = string.Empty,
                        ["page"] = "1",
                        ["limit"] = "20",
                    };
                    using (var content = new FormUrlEncodedContent(form))
                    using (var apiReq = new HttpRequestMessage(HttpMethod.Post, apiUrl) { Content = content })
                    {
                        apiReq.Headers.TryAddWithoutValidation("User-Agent", userAgent);
                        apiReq.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
                        apiReq.Headers.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9");
                        apiReq.Headers.TryAddWithoutValidation("Referer", SiteOrigin + "/");
                        apiReq.Headers.TryAddWithoutValidation("Origin", SiteOrigin);
                        apiReq.Headers.TryAddWithoutValidation("X-Requested-With", "XMLHttpRequest");
                        apiReq.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
                        if (token.Length > 0)
                        {
                            apiReq.Headers.TryAddWithoutValidation("Authorization", token);
                        }

                        using (HttpResponseMessage apiResp = await Http.SendAsync(apiReq, cts.Token).ConfigureAwait(false))
                        {
                            string body = await apiResp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
                            ParseResponse((int)apiResp.StatusCode, body, result);
                        }
                    }

                    return result;
                }
                catch (OperationCanceledException)
                {
                    result.Error = ErrorTimeout;
                    return result;
                }
                catch (Exception ex)
                {
                    result.Error = DescribeException(ex);
                    return result;
                }
                finally
                {
                    QueryLock.Release();
                }
            }
        }

        /// <summary>
        /// 解析接口 JSON 响应。
        /// 接口结构：{code, msg, data:{count, data:[{uid,level,name,phone,...}], zx_count, is_all_invite}, timestamp}
        /// </summary>
        private static void ParseResponse(int statusCode, string body, TeamSearchResult result)
        {
            if (statusCode >= 400)
            {
                result.Error = "接口返回 HTTP " + statusCode;
                return;
            }
            if (string.IsNullOrWhiteSpace(body))
            {
                result.Error = ErrorEmpty;
                return;
            }
            // WAF 拦截时返回的是 HTML 页面而不是 JSON
            string trimmed = body.TrimStart();
            if (trimmed.Length == 0 || trimmed[0] != '{')
            {
                result.Error = ErrorNonJson;
                return;
            }

            using (JsonDocument doc = JsonDocument.Parse(body))
            {
                JsonElement api = doc.RootElement;
                int code = api.TryGetProperty("code", out JsonElement codeEl) && codeEl.ValueKind == JsonValueKind.Number
                    ? codeEl.GetInt32()
                    : -1;
                string msg = api.TryGetProperty("msg", out JsonElement msgEl) && msgEl.ValueKind == JsonValueKind.String
                    ? msgEl.GetString()
                    : string.Empty;
                result.ApiCode = code;
                result.Msg = msg ?? string.Empty;

                if (code != 1)
                {
                    result.Error = string.IsNullOrWhiteSpace(result.Msg) ? "接口返回失败码 " + code : result.Msg;
                    return;
                }

                if (api.TryGetProperty("data", out JsonElement dataObj) && dataObj.ValueKind == JsonValueKind.Object)
                {
                    int count = 0;
                    if (dataObj.TryGetProperty("count", out JsonElement countEl) && countEl.ValueKind == JsonValueKind.Number)
                    {
                        count = countEl.GetInt32();
                    }
                    result.ZxCount = dataObj.TryGetProperty("zx_count", out JsonElement zxEl) && zxEl.ValueKind == JsonValueKind.Number
                        ? zxEl.GetInt32()
                        : 0;
                    result.IsAllInvite = dataObj.TryGetProperty("is_all_invite", out JsonElement aiEl) && aiEl.ValueKind == JsonValueKind.Number
                        ? aiEl.GetInt32()
                        : 0;

                    var members = new List<TeamMemberInfo>();
                    if (dataObj.TryGetProperty("data", out JsonElement arrEl) && arrEl.ValueKind == JsonValueKind.Array)
                    {
                        if (count == 0)
                        {
                            count = arrEl.GetArrayLength();
                        }
                        foreach (JsonElement item in arrEl.EnumerateArray())
                        {
                            members.Add(ParseMember(item));
                        }
                    }
                    result.Count = count;
                    result.IsInvite = count >= 1;
                    result.Members = members;
                    // 落库用：data 对象整体 JSON（含 count/data 数组/zx_count/is_all_invite）
                    result.DataJson = dataObj.GetRawText();
                }
                result.Ok = true;
            }
        }

        /// <summary>把响应的 Set-Cookie 合并进现有 Cookie 头字符串（同名覆盖，只取 name=value 部分）。</summary>
        private static string MergeSetCookies(string cookieHeader, HttpResponseMessage response)
        {
            if (!response.Headers.TryGetValues("Set-Cookie", out IEnumerable<string> setCookies))
            {
                return cookieHeader;
            }
            var dict = ParseCookies(cookieHeader);
            foreach (string raw in setCookies)
            {
                string first = raw.Split(';')[0];
                int idx = first.IndexOf('=');
                if (idx <= 0) continue;
                string name = first.Substring(0, idx).Trim();
                if (name.Length == 0) continue;
                dict[name] = first.Substring(idx + 1).Trim();
            }
            return string.Join("; ", dict.Select(p => p.Key + "=" + p.Value));
        }

        private static TeamMemberInfo ParseMember(JsonElement item)
        {
            var member = new TeamMemberInfo
            {
                Uid = GetString(item, "uid"),
                Level = GetString(item, "level"),
                Name = GetString(item, "name"),
                Phone = GetString(item, "phone"),
                HasNextTeam = GetString(item, "has_next_team"),
                Status = GetString(item, "status"),
                CreatedAt = GetString(item, "created_at"),
                InvitedOpenVip = GetInt(item, "invited_open_vip"),
                CyMoney = GetInt(item, "cy_money"),
                Money = GetInt(item, "money"),
                CjNum = GetInt(item, "cj_num"),
            };
            return member;
        }

        private static string GetString(JsonElement item, string prop)
        {
            return item.TryGetProperty(prop, out JsonElement el) && el.ValueKind == JsonValueKind.String
                ? el.GetString()
                : string.Empty;
        }

        private static int? GetInt(JsonElement item, string prop)
        {
            if (item.TryGetProperty(prop, out JsonElement el) && el.ValueKind == JsonValueKind.Number)
            {
                return el.GetInt32();
            }
            return null;
        }

        /// <summary>解析 "k=v; k2=v2" 形式的 Cookie 头为字典。</summary>
        private static Dictionary<string, string> ParseCookies(string cookieHeader)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(cookieHeader))
            {
                return dict;
            }
            foreach (var seg in cookieHeader.Split(';'))
            {
                if (string.IsNullOrWhiteSpace(seg)) continue;
                var idx = seg.IndexOf('=');
                var k = (idx < 0 ? seg : seg.Substring(0, idx)).Trim();
                if (k.Length == 0) continue;
                dict[k] = idx < 0 ? "" : seg.Substring(idx + 1).Trim();
            }
            return dict;
        }

        /// <summary>创建复用连接池的 HttpClient（自动解压 gzip/deflate/br，超时由 CancellationTokenSource 控制）。</summary>
        private static HttpClient CreateHttpClient()
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
                // Cookie 由每个请求手动设置 Cookie 头，避免 CookieContainer 跨请求串号
                UseCookies = false,
                AllowAutoRedirect = true,
            };
            return new HttpClient(handler)
            {
                // 不用内置 Timeout，改由 QueryTotalTimeout + CancellationTokenSource 统一兜底
                Timeout = System.Threading.Timeout.InfiniteTimeSpan,
            };
        }

        /// <summary>把请求异常翻译成可展示的中文原因，不泄露内部细节。</summary>
        private static string DescribeException(Exception ex)
        {
            string message = ex == null ? string.Empty : (ex.Message ?? string.Empty);
            if (ex is HttpRequestException)
            {
                string inner = ex.InnerException != null ? ex.InnerException.Message : message;
                string line = inner.Split('\n')[0].Trim();
                return "网络请求失败" + (line.Length > 0 ? "：" + line : "");
            }
            if (message.IndexOf("Timeout", StringComparison.OrdinalIgnoreCase) >= 0 ||
                message.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ErrorTimeout;
            }
            string firstLine = message.Split('\n')[0].Trim();
            if (firstLine.Length > 120)
            {
                firstLine = firstLine.Substring(0, 120);
            }
            if (firstLine.Length == 0)
            {
                return "查询失败";
            }
            return "查询失败：" + firstLine;
        }
    }

    /// <summary>团队查询结果（成功时 Ok=true；失败时 Error 为中文原因）。</summary>
    public sealed class TeamSearchResult
    {
        /// <summary>查询是否成功完成（接口 code==1）</summary>
        public bool Ok { get; set; }

        /// <summary>失败原因（成功时为 null）</summary>
        public string Error { get; set; }

        /// <summary>接口返回 code</summary>
        public int ApiCode { get; set; }

        /// <summary>接口返回 msg（如"查询成功"）</summary>
        public string Msg { get; set; }

        /// <summary>成员总数（data.count，缺失时用数组长度兜底）</summary>
        public int Count { get; set; }

        /// <summary>是否邀请（data.count>=1）</summary>
        public bool IsInvite { get; set; }

        /// <summary>直系成员数（data.zx_count）</summary>
        public int ZxCount { get; set; }

        /// <summary>是否全部为邀请（data.is_all_invite）</summary>
        public int IsAllInvite { get; set; }

        /// <summary>成员列表</summary>
        public List<TeamMemberInfo> Members { get; set; } = new List<TeamMemberInfo>();

        /// <summary>接口返回的 data 对象整体 JSON（落库用）</summary>
        public string DataJson { get; set; }
    }

    /// <summary>团队成员信息（对应接口 data.data 数组元素）。</summary>
    public sealed class TeamMemberInfo
    {
        public string Uid { get; set; }
        public string Level { get; set; }
        public string Name { get; set; }
        public string Phone { get; set; }
        public string HasNextTeam { get; set; }
        public int? InvitedOpenVip { get; set; }
        public string Status { get; set; }
        public string CreatedAt { get; set; }
        public int? CyMoney { get; set; }
        public int? Money { get; set; }
        public int? CjNum { get; set; }
    }
}