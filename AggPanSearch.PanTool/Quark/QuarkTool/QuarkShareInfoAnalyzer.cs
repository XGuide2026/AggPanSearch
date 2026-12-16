using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Playwright;
using HtmlAgilityPack;
using AggPanSearch.PanTool.Common;

namespace AggPanSearch.PanTool.Quark
{
    /// <summary>
    /// 描 述：网盘分享页「资源信息分析」结果（三字段）。
    /// 对应数据库 pan_source_collect / pan_source 三个新列：
    ///   FileCount            文件个数   int?          提取自「共 N 个文件」
    ///   FileSize             文件大小   int?          提取自统计行内的带单位数字（如 6.2G），
    ///                                                  按 1024 进制换算为 M（6.2G -> 6349M）后入库
    ///   ShareValidityPeriod  资源有效期 string?       提取自统计区第二个 span（如 永久有效）
    /// </summary>
    public sealed class PanSourceInfoStat
    {
        public int? FileCount { get; set; }
        public int? FileSize { get; set; }
        public string ShareValidityPeriod { get; set; } = string.Empty;

        /// <summary>是否解析出至少一个有效字段。</summary>
        public bool HasAny
        {
            get
            {
                return FileCount != null && FileCount.Value > 0
                    || FileSize != null && FileSize.Value > 0
                    || ShareValidityPeriod.Length > 0;
            }
        }
    }

    /// <summary>
    /// 描 述：夸克分享页统计信息分析器（Playwright 无头 Chromium，桌面视口）。
    /// 打开夸克分享链接，等待页面统计区 .info-stat 渲染，取容器 HTML 用 HtmlAgilityPack
    /// 按 DOM 结构解析出「文件个数 / 文件大小 / 资源有效期」三字段（不使用正则解析页面）。页面残废原因（提取码 / 失效 /
    /// 超时 / 缺浏览器）返回可直接展示的中文文案，与截图器约定的错误文案保持一致。
    /// 浏览器进程在进程内复用，任务内串行调用；不记录含提取码的完整 URL。
    /// 页面结构示例（用户提供）：
    ///   <div class="info-stat"><span>共 112 个文件 6.2G</span><span>永久有效</span><span class="report-btn">举报</span></div>
    /// </summary>
    public static class QuarkShareInfoAnalyzer
    {
        public const string ErrorNotQuark = "仅支持夸克资源";
        public const string ErrorInvalidUrl = "资源链接不正确";
        public const string ErrorTimeout = "页面加载超时";
        public const string ErrorPassword = "需要提取码";
        public const string ErrorShareGone = "分享链接已失效";
        public const string ErrorBrowserMissing = "服务器未安装 Chromium（请执行 playwright install chromium）";
        public const string ErrorNoStat = "未读取到文件统计信息";

        /// <summary>桌面视口宽高（CSS 像素），与 PC 版分享页 DOM 一致。</summary>
        private const int ViewportWidth = 1280;
        private const int ViewportHeight = 720;

        /// <summary>页面跳转超时。</summary>
        private const int NavigationTimeoutMs = 25000;

        /// <summary>等待统计区 .info-stat 渲染的超时。</summary>
        private const int InfoStatTimeoutMs = 12000;

        /// <summary>资源有效期原文最大长度（varchar(100)）。</summary>
        private const int MaxValidityLength = 100;

        /// <summary>文件大小单位换算（1024 进制，存储单位 M）。</summary>
        private const int BytePerMB = 1024 * 1024;

        private static readonly SemaphoreSlim BrowserLock = new SemaphoreSlim(1, 1);
        private static IPlaywright s_playwright;
        private static IBrowser s_browser;

        /// <summary>
        /// 分析网盘分享页并返回三字段（成功时 Error 为空）。
        /// 失败原因均为可直接展示给用户的中文短句。
        /// </summary>
        public static async Task<(PanSourceInfoStat Stat, string Error)> AnalyzeAsync(
            string shareUrl, string code, CancellationToken token)
        {
            if (!TryNormalizeUrl(shareUrl, code, out string targetUrl, out string urlError))
            {
                return (null, urlError);
            }

            token.ThrowIfCancellationRequested();

            IBrowser browser;
            try
            {
                browser = await GetBrowserAsync(token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                return (null, DescribeException(ex));
            }

            IBrowserContext context = null;
            IPage page = null;
            try
            {
                context = await browser.NewContextAsync(new BrowserNewContextOptions
                {
                    ViewportSize = new ViewportSize { Width = ViewportWidth, Height = ViewportHeight },
                    Locale = "zh-CN",
                }).ConfigureAwait(false);

                page = await context.NewPageAsync().ConfigureAwait(false);
                page.SetDefaultTimeout(InfoStatTimeoutMs);

                await page.GotoAsync(targetUrl, new PageGotoOptions
                {
                    WaitUntil = WaitUntilState.DOMContentLoaded,
                    Timeout = NavigationTimeoutMs,
                }).ConfigureAwait(false);

                token.ThrowIfCancellationRequested();

                // 等待 SPA 渲染出统计区 .info-stat；渲染不出来多半是提取码 / 失效 / 网络问题
                bool ready = await WaitForInfoStatAsync(page).ConfigureAwait(false);
                if (!ready)
                {
                    return (null, await DetectBlockReasonAsync(page).ConfigureAwait(false));
                }

                token.ThrowIfCancellationRequested();

                PanSourceInfoStat stat = await ReadInfoStatAsync(page).ConfigureAwait(false);
                if (!stat.HasAny)
                {
                    return (null, ErrorNoStat);
                }
                return (stat, string.Empty);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // 超时可能以不同异常类型抛出，统一转成可展示的中文原因
                return (null, DescribeException(ex));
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
            }
        }

        /// <summary>等待统计区 .info-stat 出现。</summary>
        private static async Task<bool> WaitForInfoStatAsync(IPage page)
        {
            try
            {
                await page.WaitForSelectorAsync(".info-stat", new PageWaitForSelectorOptions
                {
                    Timeout = InfoStatTimeoutMs,
                }).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                if (ex is OperationCanceledException)
                {
                    throw;
                }
                PanToolLogger.Info($"资源信息分析等待 .info-stat 失败：{ex.Message}");
                return false;
            }
            // 统计区渲染后稍等布局稳定，避免读到骨架屏残留
            await Task.Delay(600).ConfigureAwait(false);
            return true;
        }

        /// <summary>
        /// 读取统计区 HTML：逐个 .info-stat 容器取 outerHTML（只带统计区片段，不整页交给解析器），
        /// 再交给 HtmlAgilityPack 按 DOM 结构解析，不使用正则。
        /// </summary>
        private static async Task<PanSourceInfoStat> ReadInfoStatAsync(IPage page)
        {
            string json;
            try
            {
                json = await page.EvaluateAsync<string>(@"() => {
                    const fragments = [];
                    for (const c of document.querySelectorAll('.info-stat')) {
                        fragments.push(c.outerHTML || '');
                    }
                    return JSON.stringify(fragments);
                }").ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                if (ex is OperationCanceledException)
                {
                    throw;
                }
                PanToolLogger.Info($"资源信息分析读取统计区失败：{ex.Message}");
                return new PanSourceInfoStat();
            }

            return ParseStatHtml(json);
        }

        /// <summary>
        /// 用 HtmlAgilityPack 解析统计区片段（现有解析框架）：
        ///   1) 装载片段 DOM，定位 .info-stat 容器；容器下有直接子 span 时逐个子 span 成行，
        ///      否则容器自身文本成行（兼容结构差异）；
        ///   2) 跳过 class 含 report / 文本含「举报」的行；
        ///   3) 第一个有效行按字符扫描解析出「文件个数」「文件大小」（见 <see cref="ParseCountAndSize"/>）；
        ///   4) 之后第一个有效行作为 ShareValidityPeriod 原文（如「永久有效」）。
        /// </summary>
        private static PanSourceInfoStat ParseStatHtml(string json)
        {
            PanSourceInfoStat stat = new PanSourceInfoStat();
            if (string.IsNullOrWhiteSpace(json))
            {
                return stat;
            }

            JsonElement root;
            try
            {
                using (JsonDocument doc = JsonDocument.Parse(json))
                {
                    root = doc.RootElement.Clone();
                }
            }
            catch (Exception ex)
            {
                PanToolLogger.Info($"资源信息分析解析统计区 JSON 失败：{ex.Message}");
                return stat;
            }

            bool firstSeen = false;
            foreach (JsonElement item in root.EnumerateArray())
            {
                string fragment = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
                if (string.IsNullOrWhiteSpace(fragment))
                {
                    continue;
                }

                foreach (KeyValuePair<string, string> row in ReadInfoStatRows(fragment))
                {
                    string cls = row.Key;
                    string text = row.Value;
                    if (text.Length == 0 ||
                        cls.IndexOf("report", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        text.IndexOf("举报", StringComparison.Ordinal) >= 0)
                    {
                        continue;
                    }

                    if (!firstSeen)
                    {
                        firstSeen = true;
                        ParseCountAndSize(text, stat);
                    }
                    else if (stat.ShareValidityPeriod.Length == 0)
                    {
                        stat.ShareValidityPeriod = Truncate(text, MaxValidityLength);
                    }
                }
            }

            return stat;
        }

        /// <summary>
        /// 把一个 .info-stat 片段装载为 DOM，返回「class 小写 + 规范化文本」的行集合。
        /// 容器优先按 class 包含 info-stat 定位，定位不到时退回片段根节点。
        /// </summary>
        private static List<KeyValuePair<string, string>> ReadInfoStatRows(string fragment)
        {
            List<KeyValuePair<string, string>> rows = new List<KeyValuePair<string, string>>();
            HtmlDocument doc = new HtmlDocument
            {
                // 统计区虽小，仍开启容错修复，避免个别分享页缺闭合标签导致节点被吞
                OptionFixNestedTags = true,
                OptionAutoCloseOnEnd = true,
            };
            doc.LoadHtml(fragment);

            HtmlNode container = doc.DocumentNode.SelectSingleNode(
                "//*[contains(concat(' ', normalize-space(@class), ' '), ' info-stat ')]");
            if (container == null)
            {
                container = doc.DocumentNode;
            }

            HtmlNodeCollection spans = container.SelectNodes("./span");
            if (spans != null && spans.Count > 0)
            {
                // 兼容「统计文本直接挂在容器上、有效期在子 span 里」的结构：容器直属文本优先成行
                string ownText = GetOwnText(container);
                if (ownText.Length > 0)
                {
                    rows.Add(new KeyValuePair<string, string>(GetClassText(container), ownText));
                }
                foreach (HtmlNode span in spans)
                {
                    rows.Add(new KeyValuePair<string, string>(
                        GetClassText(span), NormalizeWhitespace(span.InnerText)));
                }
            }
            else
            {
                rows.Add(new KeyValuePair<string, string>(
                    GetClassText(container), NormalizeWhitespace(container.InnerText)));
            }

            return rows;
        }

        /// <summary>取节点下直属文本节点（不含子元素内文本），兼容统计文本直接挂在容器上的页面结构。</summary>
        private static string GetOwnText(HtmlNode node)
        {
            if (node == null || !node.HasChildNodes)
            {
                return string.Empty;
            }
            StringBuilder sb = new StringBuilder();
            foreach (HtmlNode child in node.ChildNodes)
            {
                if (child.NodeType == HtmlNodeType.Text)
                {
                    sb.Append(child.InnerText);
                }
            }
            return NormalizeWhitespace(sb.ToString());
        }

        /// <summary>取节点 class 属性（小写），无 class 返回空串。</summary>
        private static string GetClassText(HtmlNode node)
        {
            string cls = node.GetAttributeValue("class", string.Empty) ?? string.Empty;
            return cls.ToLowerInvariant();
        }

        /// <summary>
        /// 按字符扫描一行统计文本（如「共 112 个文件 6.2G」），不依赖正则：
        ///   - 数字后紧跟 ASCII 单位字母（B/K/KB/M/MB/G/GB/T/TB/P/PB）视为文件大小，
        ///     按 1024 进制换算为 M（如 6.2G -> 6349M），不足 1M 视为未知；
        ///   - 无单位的纯整数视为文件个数（如 112 个文件中的 112）；
        ///   - 两者都没解析出来的行按资源有效期处理。
        /// </summary>
        private static void ParseCountAndSize(string text, PanSourceInfoStat stat)
        {
            bool foundCount = false;
            bool foundSize = false;
            int index = 0;
            while (index < text.Length)
            {
                if (!IsAsciiDigit(text[index]))
                {
                    index++;
                    continue;
                }

                int start = index;
                while (index < text.Length && IsAsciiDigit(text[index]))
                {
                    index++;
                }
                bool hasDecimal = false;
                if (index + 1 < text.Length && text[index] == '.' && IsAsciiDigit(text[index + 1]))
                {
                    hasDecimal = true;
                    index++;
                    while (index < text.Length && IsAsciiDigit(text[index]))
                    {
                        index++;
                    }
                }

                string numberText = text.Substring(start, index - start);
                int unitStart = index;
                while (unitStart < text.Length && char.IsWhiteSpace(text[unitStart]))
                {
                    unitStart++;
                }
                int unitEnd = unitStart;
                while (unitEnd < text.Length && IsAsciiLetter(text[unitEnd]))
                {
                    unitEnd++;
                }
                string unit = text.Substring(unitStart, unitEnd - unitStart).ToUpperInvariant();

                if (unit.Length > 0 && TryConvertToMegabytes(numberText, unit, out double megabytes))
                {
                    index = unitEnd;
                    if (!foundSize)
                    {
                        foundSize = true;
                        if (megabytes >= 1)
                        {
                            stat.FileSize = (int)Math.Round(megabytes, MidpointRounding.AwayFromZero);
                        }
                    }
                }
                else if (!hasDecimal && !foundCount &&
                    int.TryParse(numberText, NumberStyles.None, CultureInfo.InvariantCulture, out int count) &&
                    count > 0)
                {
                    stat.FileCount = count;
                    foundCount = true;
                }
            }

            if (!foundCount && !foundSize && stat.ShareValidityPeriod.Length == 0)
            {
                stat.ShareValidityPeriod = Truncate(text, MaxValidityLength);
            }
        }

        /// <summary>
        /// 数字 + 单位换算为 M（1024 进制）：1T=1024G，1G=1024M，1M=1024K(KB)，1K(KB)=1024B。
        /// 单位为已知单位时返回 true（哪怕不足 1M，交由调用方决定是否入库），未知单位返回 false。
        /// </summary>
        private static bool TryConvertToMegabytes(string numberText, string unit, out double megabytes)
        {
            megabytes = 0;
            if (!double.TryParse(numberText, NumberStyles.Float, CultureInfo.InvariantCulture, out double num) ||
                num <= 0)
            {
                return false;
            }

            switch (unit)
            {
                case "B":
                    megabytes = num / BytePerMB;
                    return true;
                case "K":
                case "KB":
                    megabytes = num / 1024;
                    return true;
                case "M":
                case "MB":
                    megabytes = num;
                    return true;
                case "G":
                case "GB":
                    megabytes = num * 1024;
                    return true;
                case "T":
                case "TB":
                    megabytes = num * 1024 * 1024;
                    return true;
                case "P":
                case "PB":
                    megabytes = num * 1024 * 1024 * 1024;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>压缩空白（含全角空格 / NBSP），用于 DOM 文本规范化。</summary>
        private static string NormalizeWhitespace(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }
            StringBuilder sb = new StringBuilder(value.Length);
            bool pendingSpace = false;
            foreach (char c in value)
            {
                if (char.IsWhiteSpace(c) || c == '\u00a0')
                {
                    if (sb.Length > 0)
                    {
                        pendingSpace = true;
                    }
                    continue;
                }
                if (pendingSpace)
                {
                    sb.Append(' ');
                    pendingSpace = false;
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        private static bool IsAsciiDigit(char c)
        {
            return c >= '0' && c <= '9';
        }

        private static bool IsAsciiLetter(char c)
        {
            return c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z';
        }

        /// <summary>浏览器进程复用：任务内串行调用，进程退出时由系统回收。</summary>
        private static async Task<IBrowser> GetBrowserAsync(CancellationToken token)
        {
            if (s_browser != null && s_browser.IsConnected)
            {
                return s_browser;
            }

            await BrowserLock.WaitAsync(token).ConfigureAwait(false);
            try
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
                    // 容器 / 小内存 Linux 机器上 /dev/shm 默认过小，会随机崩页
                    Args = new[] { "--disable-dev-shm-usage" },
                }).ConfigureAwait(false);
                return s_browser;
            }
            finally
            {
                BrowserLock.Release();
            }
        }

        /// <summary>统计区没渲染出来时判断原因（提取码 / 失效 / 超时）。</summary>
        private static async Task<string> DetectBlockReasonAsync(IPage page)
        {
            string text;
            try
            {
                text = await page.EvaluateAsync<string>(@"() => {
                    const hasPassword = !!document.querySelector('input[type=""password""]') ||
                        !!document.querySelector('input[placeholder*=""提取码""]') ||
                        !!document.querySelector('input[placeholder*=""密码""]');
                    const body = document.body ? document.body.innerText.replace(/\s+/g, ' ') : '';
                    return (hasPassword ? '[PWD]' : '') + body.slice(0, 600);
                }").ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                if (ex is OperationCanceledException)
                {
                    throw;
                }
                PanToolLogger.Info($"资源信息分析读取页面内容失败：{ex.Message}");
                return ErrorTimeout;
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                return ErrorTimeout;
            }
            if (text.StartsWith("[PWD]", StringComparison.Ordinal) || text.Contains("输入提取码"))
            {
                return ErrorPassword;
            }
            if (text.Contains("失效") || text.Contains("不存在") || text.Contains("来晚了") ||
                text.Contains("已取消") || text.Contains("违规"))
            {
                return ErrorShareGone;
            }
            return ErrorTimeout;
        }

        /// <summary>只接受夸克分享页链接，避免后台浏览器被指向任意地址。</summary>
        private static bool TryNormalizeUrl(string rawUrl, string code, out string targetUrl, out string error)
        {
            targetUrl = string.Empty;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(rawUrl))
            {
                error = ErrorInvalidUrl;
                return false;
            }

            string url = rawUrl.Trim();
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri uri))
            {
                error = ErrorInvalidUrl;
                return false;
            }
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            {
                error = ErrorInvalidUrl;
                return false;
            }

            string host = uri.Host.ToLowerInvariant();
            if (host != "pan.quark.cn" && !host.EndsWith(".pan.quark.cn", StringComparison.Ordinal))
            {
                error = ErrorNotQuark;
                return false;
            }
            if (!uri.AbsolutePath.StartsWith("/s/", StringComparison.OrdinalIgnoreCase))
            {
                error = ErrorInvalidUrl;
                return false;
            }

            // 链接本身带 pwd 时以链接为准，否则用记录的提取码补上
            if (!string.IsNullOrWhiteSpace(code) &&
                url.IndexOf("pwd=", StringComparison.OrdinalIgnoreCase) < 0)
            {
                url += (url.Contains('?') ? "&" : "?") + "pwd=" + Uri.EscapeDataString(code.Trim());
            }

            targetUrl = url;
            return true;
        }

        /// <summary>把 Playwright 异常翻译成可展示的中文原因，避免把堆栈抛给前端。</summary>
        private static string DescribeException(Exception ex)
        {
            string message = ex == null ? string.Empty : (ex.Message ?? string.Empty);
            if (message.IndexOf("Executable doesn't exist", StringComparison.OrdinalIgnoreCase) >= 0 ||
                message.IndexOf("playwright install", StringComparison.OrdinalIgnoreCase) >= 0 ||
                message.IndexOf("BrowserType.launch", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ErrorBrowserMissing;
            }

            string firstLine = message.Split('\n')[0].Trim();
            if (firstLine.Length > 120)
            {
                firstLine = firstLine.Substring(0, 120);
            }
            if (firstLine.Length == 0)
            {
                return "资源信息分析失败";
            }
            if (firstLine.IndexOf("Timeout", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ErrorTimeout;
            }
            return "资源信息分析失败：" + firstLine;
        }

        /// <summary>按字符数截断，超长截断并清理首尾空白。</summary>
        private static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }
            string text = value.Trim();
            return text.Length <= maxLength ? text : text.Substring(0, maxLength);
        }
    }
}