using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Playwright;
using AggPanSearch.Util;

namespace AggPanSearch.Business.PanManage
{
    /// <summary>
    /// 描 述：tg.bd.cn 团队下级查询服务（Playwright 无头 Chromium）。
    /// 携带 appsettings（RtbApi:Cookie / RtbApi:Authorization）先在站点首页完成 WAF 会话，
    /// 再在同源页面内 fetch 调 /api/user/g_team_user_list 接口，规避 WAF 校验。
    /// 浏览器进程在进程内复用，全局 SemaphoreSlim（1,1）把整个查询串行化，避免并发会话互相干扰。
    /// </summary>
    public static class TeamSearchService
    {
        public const string ErrorNoCookie = "未配置 tg 接口 Cookie，请在 appsettings 的 RtbApi:Cookie 填写";
        public const string ErrorTimeout = "查询超时";
        public const string ErrorBrowserMissing = "服务器未安装 Chromium（请执行 playwright install chromium）";
        public const string ErrorEmpty = "接口返回内容为空";

        /// <summary>单次页面跳转 / fetch 超时。整段操作另用 CancellationTokenSource 兜底。</summary>
        private const int OpTimeoutMs = 30000;

        /// <summary>整个查询（含打开首页建立会话 + 调接口）的最长耗时时长。</summary>
        private static readonly TimeSpan QueryTotalTimeout = TimeSpan.FromSeconds(40);

        private static readonly SemaphoreSlim BrowserLock = new SemaphoreSlim(1, 1);
        private static IPlaywright s_playwright;
        private static IBrowser s_browser;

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
                    await BrowserLock.WaitAsync(cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    result.Error = ErrorTimeout;
                    return result;
                }

                IBrowserContext context = null;
                IPage page = null;
                try
                {
                    cts.Token.ThrowIfCancellationRequested();

                    IBrowser browser;
                    try
                    {
                        browser = await GetBrowserAsync().ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        result.Error = DescribeException(ex);
                        return result;
                    }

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

                    var cookies = ParseCookies(cookieHeader);
                    if (cookies.Count == 0)
                    {
                        result.Error = ErrorNoCookie;
                        return result;
                    }

                    // 与网页一致的 POST 表单参数（keywords 为手机号）
                    var form = string.Join("&",
                        new[]
                        {
                            ("keywords", keywords ?? ""),
                            ("start_date", ""),
                            ("end_date", ""),
                            ("page", "1"),
                            ("limit", "20"),
                        }.Select(p => p.Item1 + "=" + Uri.EscapeDataString(p.Item2)));

                    context = await browser.NewContextAsync(new BrowserNewContextOptions
                    {
                        Locale = "zh-CN",
                        UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36",
                    }).ConfigureAwait(false);

                    // 注入 Cookie（逐个设置，scope 限定 tg.bd.cn）
                    foreach (var pair in cookies)
                    {
                        await context.AddCookiesAsync(new[]
                        {
                            new Microsoft.Playwright.Cookie
                            {
                                Name = pair.Key,
                                Value = pair.Value,
                                Url = "https://tg.bd.cn",
                            }
                        }).ConfigureAwait(false);
                    }

                    page = await context.NewPageAsync().ConfigureAwait(false);
                    page.SetDefaultTimeout(OpTimeoutMs);

                    // 先打开站点首页，完成 WAF / 会话初始化；失败自动抛出由外层统一转成中文提示
                    await page.GotoAsync("https://tg.bd.cn/", new PageGotoOptions
                    {
                        WaitUntil = WaitUntilState.DOMContentLoaded,
                        Timeout = OpTimeoutMs,
                    }).ConfigureAwait(false);

                    cts.Token.ThrowIfCancellationRequested();

                    // 同源页面内 fetch：Cookie 由浏览器自动携带，Authorization 手动注入
                    var apiJson = await page.EvaluateAsync<string>(@"(o) => new Promise((resolve) => {
                        fetch(o.url, {
                            method: 'POST',
                            headers: { 'Authorization': o.token, 'Content-Type': 'application/x-www-form-urlencoded; charset=UTF-8' },
                            credentials: 'same-origin',
                            body: o.form,
                        })
                        .then(async (r) => resolve(JSON.stringify({ status: r.status, body: await r.text() })))
                        .catch((e) => resolve(JSON.stringify({ error: String((e && e.message) || e) })));
                    })", new { url = apiUrl, token = token, form = form }).ConfigureAwait(false);

                    cts.Token.ThrowIfCancellationRequested();

                    ParseResponse(apiJson, result);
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
                    if (page != null)
                    {
                        try { await page.CloseAsync().ConfigureAwait(false); } catch { }
                    }
                    if (context != null)
                    {
                        try { await context.DisposeAsync().ConfigureAwait(false); } catch { }
                    }
                    BrowserLock.Release();
                }
            }
        }

        /// <summary>
        /// 解析 fetch 包装（status/body 或 error）与接口 JSON 结构。
        /// 接口结构：{code, msg, data:{count, data:[{uid,level,name,phone,...}], zx_count, is_all_invite}, timestamp}
        /// </summary>
        private static void ParseResponse(string apiJson, TeamSearchResult result)
        {
            using (JsonDocument wrap = JsonDocument.Parse(apiJson))
            {
                JsonElement root = wrap.RootElement;
                if (root.TryGetProperty("error", out JsonElement errEl) &&
                    errEl.ValueKind == JsonValueKind.String)
                {
                    result.Error = "接口请求失败：" + errEl.GetString();
                    return;
                }
                if (!root.TryGetProperty("status", out JsonElement statusEl))
                {
                    result.Error = "接口响应格式异常";
                    return;
                }
                int status = statusEl.GetInt32();
                if (status >= 400)
                {
                    result.Error = "接口返回 HTTP " + status;
                    return;
                }
                string body = root.TryGetProperty("body", out JsonElement bodyEl) && bodyEl.ValueKind == JsonValueKind.String
                    ? bodyEl.GetString()
                    : string.Empty;
                if (string.IsNullOrWhiteSpace(body))
                {
                    result.Error = ErrorEmpty;
                    return;
                }

                using (JsonDocument doc = JsonDocument.Parse(body))
                {
                    JsonElement api = doc.RootElement;
                    int code = api.TryGetProperty("code", out JsonElement codeEl) ? codeEl.GetInt32() : -1;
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

        /// <summary>浏览器进程复用：调用方已持有 BrowserLock，此处不再加锁。</summary>
        private static async Task<IBrowser> GetBrowserAsync()
        {
            if (s_browser != null && s_browser.IsConnected)
            {
                return s_browser;
            }
            if (s_browser != null)
            {
                // 浏览器进程异常退出后重建
                try { await s_browser.DisposeAsync().ConfigureAwait(false); } catch { }
                s_browser = null;
            }
            if (s_playwright == null)
            {
                s_playwright = await Playwright.CreateAsync().ConfigureAwait(false);
            }
            s_browser = await s_playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
            {
                Headless = true,
                // 容器 / 小内存机器上 /dev/shm 默认过小，会随机崩页
                Args = new[] { "--disable-dev-shm-usage" },
            }).ConfigureAwait(false);
            return s_browser;
        }

        /// <summary>把 Playwright 异常翻译成可展示的中文原因，不泄露内部细节。</summary>
        private static string DescribeException(Exception ex)
        {
            string message = ex == null ? string.Empty : (ex.Message ?? string.Empty);
            if (message.IndexOf("Executable doesn't exist", StringComparison.OrdinalIgnoreCase) >= 0 ||
                message.IndexOf("playwright install", StringComparison.OrdinalIgnoreCase) >= 0 ||
                message.IndexOf("BrowserType.launch", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ErrorBrowserMissing;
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