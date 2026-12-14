using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AggPanSearch.PanTool.Quark
{
    /// <summary>
    /// 描 述：夸克网盘接口客户端公共基类。
    /// 只做 HTTP 与协议解析，不感知业务与数据库。
    /// 所有请求共用静态 HttpClient（连接池复用、默认直连不走系统代理），
    /// Cookie 由调用方传入并逐请求写入，避免多任务串味。
    /// 分享能力见 <see cref="QuarkShareClient"/>，转存能力见 <see cref="QuarkTransferClient"/>。
    /// </summary>
    public class QuarkPanClient
    {
        private const string BaseUrl = "https://drive-pc.quark.cn/1/clouddrive";

        protected const string DefaultQuery = "pr=ucpro&fr=pc&uc_param_str=";

        private const string Origin = "https://pan.quark.cn";

        private const string UserAgent =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

        private static readonly HttpClient Client = CreateClient();

        /// <summary>粘贴 Cookie 时常见的脏字符：换行、制表、不间断空格、零宽字符、BOM。</summary>
        private static readonly Regex CookieDirtyChars = new Regex(
            @"[\s\u00A0\u200B-\u200D\uFEFF]+",
            RegexOptions.Compiled);

        private readonly string cookie;

        public QuarkPanClient(string cookie)
        {
            this.cookie = NormalizeCookie(cookie);
        }

        /// <summary>
        /// 规范化 Cookie 输入，兼容四种粘贴形态：
        /// 1) 请求头原样（推荐）：<c>__puus=xxx; __pus=yyy</c>
        /// 2) JSON 数组（DevTools / 插件导出）：<c>[{"name":"__puus","value":"xxx","domain":".quark.cn"}]</c>
        /// 3) JSON 对象：<c>{"__puus":"xxx"}</c> 或 <c>{"cookies":[...]}</c>
        /// 4) DevTools Application→Cookies 表格复制（tab 分隔多行）
        /// 统一输出为可直接写入请求头的一行字符串；去空白/全角标点是为了避免网关判为非法请求（HTTP 400）。
        /// </summary>
        private static string NormalizeCookie(string raw)
        {
            string text = (raw ?? string.Empty).Trim();
            if (text.Length == 0)
            {
                return string.Empty;
            }
            if (TryConvertJsonCookie(text, out string fromJson))
            {
                return fromJson;
            }
            if (TryConvertTableCookie(text, out string fromTable))
            {
                return fromTable;
            }
            if (text.StartsWith("Cookie:", StringComparison.OrdinalIgnoreCase))
            {
                text = text.Substring(7);
            }
            text = CookieDirtyChars.Replace(text, string.Empty);
            // 中文输入法下的全角分号/逗号
            text = text.Replace('；', ';').Replace('，', ',');
            return text.Trim();
        }

        /// <summary>把插件/DveTools 导出的 JSON 形式 Cookie 转成请求头字符串；不是 JSON 时返回 false。</summary>
        private static bool TryConvertJsonCookie(string text, out string cookie)
        {
            cookie = string.Empty;
            if (text[0] != '{' && text[0] != '[')
            {
                return false;
            }

            JToken token;
            try
            {
                token = JToken.Parse(text);
            }
            catch (Exception)
            {
                return false;
            }

            List<CookiePair> pairs = new List<CookiePair>();
            CollectCookiePairs(token, pairs);
            return BuildCookieHeader(pairs, out cookie);
        }

        /// <summary>解析 DevTools → Application → Cookies 表格复制出来的多行 tab 分隔文本。</summary>
        private static bool TryConvertTableCookie(string text, out string cookie)
        {
            cookie = string.Empty;
            if (text.IndexOf('\t') < 0 || text.IndexOf('\n') < 0)
            {
                return false;
            }

            List<CookiePair> pairs = new List<CookiePair>();
            string[] lines = text.Replace("\r", string.Empty).Split('\n');
            foreach (string line in lines)
            {
                string[] cells = line.Split('\t');
                if (cells.Length < 2)
                {
                    continue;
                }

                string name = cells[0].Trim();
                string value = cells[1].Trim();
                // 表头行（Name / 名称）与明显无效的行直接跳过
                if (name.Length == 0 || value.Length == 0
                    || string.Equals(name, "name", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, "名称", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string domain = string.Empty;
                foreach (string cell in cells)
                {
                    if (cell.IndexOf("quark", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        domain = cell.Trim();
                        break;
                    }
                }
                pairs.Add(new CookiePair { Name = name, Value = value, Domain = domain });
            }
            return BuildCookieHeader(pairs, out cookie);
        }

        /// <summary>把解析出的 Cookie 键值拼成请求头；混入其它站点时优先保留夸克域。</summary>
        private static bool BuildCookieHeader(List<CookiePair> pairs, out string cookie)
        {
            cookie = string.Empty;
            if (pairs.Count == 0)
            {
                return false;
            }

            List<CookiePair> quarkPairs = pairs
                .Where(p => p.Domain.IndexOf("quark", StringComparison.OrdinalIgnoreCase) >= 0)
                .ToList();
            if (quarkPairs.Count > 0)
            {
                pairs = quarkPairs;
            }

            cookie = string.Join("; ", pairs
                .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First().Name + "=" + g.First().Value));
            return cookie.Length > 0;
        }

        private static void CollectCookiePairs(JToken token, List<CookiePair> pairs)
        {
            if (token is JArray array)
            {
                foreach (JToken item in array)
                {
                    CollectCookiePairs(item, pairs);
                }
                return;
            }

            if (!(token is JObject obj))
            {
                return;
            }

            // EditThisCookie 等插件导出：{"cookies":[{...}]}
            JProperty cookiesNode = FindProperty(obj, "cookies");
            if (cookiesNode != null && cookiesNode.Value is JArray)
            {
                CollectCookiePairs(cookiesNode.Value, pairs);
                return;
            }

            // 单项：{"name":"__puus","value":"xxx","domain":".quark.cn"}
            string name = ReadJsonString(obj, "name");
            if (name.Length > 0)
            {
                pairs.Add(new CookiePair
                {
                    Name = name,
                    Value = ReadJsonString(obj, "value"),
                    Domain = ReadJsonString(obj, "domain"),
                });
                return;
            }

            // 键值字典：{"__puus":"xxx","__pus":"yyy"}
            foreach (JProperty property in obj.Properties())
            {
                if (property.Value.Type == JTokenType.Object || property.Value.Type == JTokenType.Array)
                {
                    continue;
                }
                string value = property.Value.ToString();
                if (value.Length == 0)
                {
                    continue;
                }
                pairs.Add(new CookiePair { Name = property.Name, Value = value });
            }
        }

        private static string ReadJsonString(JObject obj, string key)
        {
            JProperty property = FindProperty(obj, key);
            return property == null || property.Value.Type == JTokenType.Null
                ? string.Empty
                : property.Value.ToString();
        }

        /// <summary>忽略大小写查找 JSON 属性（兼容不同插件导出的字段名）。</summary>
        private static JProperty FindProperty(JObject obj, string key)
        {
            foreach (JProperty property in obj.Properties())
            {
                if (string.Equals(property.Name, key, StringComparison.OrdinalIgnoreCase))
                {
                    return property;
                }
            }
            return null;
        }

        /// <summary>JSON / 表格形态解析出的一条 Cookie。</summary>
        private sealed class CookiePair
        {
            public string Name { get; set; } = string.Empty;

            public string Value { get; set; } = string.Empty;

            public string Domain { get; set; } = string.Empty;
        }

        /// <summary>是否已配置 Cookie（为空时所有接口调用都会抛出 CookieInvalid 异常）。</summary>
        public bool HasCookie
        {
            get { return cookie.Length > 0; }
        }

        private static HttpClient CreateClient()
        {
            SocketsHttpHandler handler = new SocketsHttpHandler
            {
                // Cookie 逐请求手动写入，关闭自动 Cookie 容器避免任务之间互相影响
                UseCookies = false,
                // 默认直连，避免继承本机系统代理（代理出口常被夸克判定为异常来源）
                UseProxy = false,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
                MaxConnectionsPerServer = 4,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                ConnectTimeout = TimeSpan.FromSeconds(15),
            };
            return new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(60),
            };
        }

        /// <summary>
        /// 校验 Cookie 是否可用（GET config），返回账号信息摘要（会员类型 / 容量），失败抛异常。
        /// </summary>
        public async Task<string> CheckCookieAsync(CancellationToken token)
        {
            if (!HasCookie)
            {
                throw new QuarkPanException(0, "未配置夸克 Cookie", true);
            }
            if (!cookie.Contains("__puus", StringComparison.OrdinalIgnoreCase))
            {
                throw new QuarkPanException(
                    0,
                    "Cookie 缺少登录态字段 __puus。请浏览器登录 pan.quark.cn → F12 → Network → 点任意 drive-pc.quark.cn 请求 → Request Headers → 复制 Cookie 整行为字符串（形如 __puus=...; __pus=...; __kp=...），不要填 JSON 文件内容",
                    true);
            }
            JObject data = await GetAsync("config", DefaultQuery, token).ConfigureAwait(false);
            string memberType = data.Value<string>("member_type") ?? string.Empty;
            long total = data.Value<long?>("total_capacity") ?? 0;
            long used = data.Value<long?>("use_capacity") ?? 0;
            if (total <= 0)
            {
                return memberType.Length > 0 ? "会员类型：" + memberType : "Cookie 可用";
            }
            return string.Format("会员类型：{0}，容量 {1:0.#} GB / 已用 {2:0.#} GB",
                memberType.Length > 0 ? memberType : "普通用户",
                total / 1024d / 1024d / 1024d,
                used / 1024d / 1024d / 1024d);
        }

        /// <summary>判断条目是否目录：优先看 dir 布尔字段，其次 file_type=0。</summary>
        protected static bool IsDirToken(JToken item)
        {
            bool? dir = item.Value<bool?>("dir");
            if (dir != null)
            {
                return dir.Value;
            }
            int? fileType = item.Value<int?>("file_type");
            return fileType != null && fileType.Value == 0;
        }

        /// <summary>把响应体压缩成一行并截断，便于放进错误提示定位问题。</summary>
        private static string CompressForMessage(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return "<空响应>";
            }
            string one = Regex.Replace(text, @"\s+", " ").Trim();
            return one.Length <= 200 ? one : one.Substring(0, 200) + "...";
        }

        protected Task<JObject> GetAsync(string path, string query, CancellationToken token)
        {
            return SendAsync(HttpMethod.Get, path, query, null, token);
        }

        protected Task<JObject> PostAsync(string path, string query, JObject body, CancellationToken token)
        {
            return SendAsync(HttpMethod.Post, path, query, body, token);
        }

        /// <summary>
        /// 发送请求并解析夸克统一响应体 {status, code, message, data}；
        /// 业务码非 0 时抛出 <see cref="QuarkPanException"/>，登录态失效单独标记。
        /// </summary>
        private async Task<JObject> SendAsync(
            HttpMethod method,
            string path,
            string query,
            JObject body,
            CancellationToken token)
        {
            if (!HasCookie)
            {
                throw new QuarkPanException(0, "未配置夸克 Cookie，请先在「网盘Cookie设置」中填写", true);
            }

            string url = BaseUrl + "/" + path.TrimStart('/') + "?" + (query ?? string.Empty);
            using HttpRequestMessage request = new HttpRequestMessage(method, url);
            request.Headers.TryAddWithoutValidation("Cookie", cookie);
            request.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
            request.Headers.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9");
            request.Headers.TryAddWithoutValidation("Origin", Origin);
            request.Headers.TryAddWithoutValidation("Referer", Origin + "/");
            request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            if (body != null)
            {
                request.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json");
            }

            HttpResponseMessage response;
            try
            {
                response = await Client.SendAsync(request, HttpCompletionOption.ResponseContentRead, token)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                throw new QuarkPanException(0, "请求夸克接口超时，请稍后重试");
            }
            catch (HttpRequestException ex)
            {
                throw new QuarkPanException(0, "请求夸克接口失败：" + ex.Message);
            }

            using (response)
            {
                int statusCode = (int)response.StatusCode;
                string text = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
                if (statusCode == 401 || statusCode == 403)
                {
                    throw new QuarkPanException(0, "夸克登录态已失效（HTTP " + statusCode + "），请更新 Cookie", true);
                }

                JObject root;
                try
                {
                    root = JObject.Parse(text);
                }
                catch (Exception)
                {
                    string snippet = CompressForMessage(text);
                    if (statusCode == 400)
                    {
                        throw new QuarkPanException(0,
                            "夸克返回 HTTP 400：请求被拒绝，通常是 Cookie 不完整或含换行/空格，"
                            + "请重新复制一行完整 Cookie（需含 __puus）后重试。响应片段：" + snippet);
                    }
                    throw new QuarkPanException(0, "夸克接口返回异常内容（HTTP " + statusCode + "），响应片段：" + snippet);
                }

                int code = root.Value<int?>("code") ?? 0;
                string message = root.Value<string>("message") ?? string.Empty;
                if (code != 0)
                {
                    string detail = message.Length > 0 ? message : "错误码 " + code;
                    bool cookieInvalid = code == QuarkPanException.CodeCookieInvalid
                        || message.Contains("登录", StringComparison.Ordinal);
                    throw new QuarkPanException(code, cookieInvalid ? "夸克 Cookie 已失效，请重新配置：" + detail : detail, cookieInvalid);
                }

                return root["data"] as JObject ?? new JObject();
            }
        }
    }
}
