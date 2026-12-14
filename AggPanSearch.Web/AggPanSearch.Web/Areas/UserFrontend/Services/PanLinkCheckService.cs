using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AggPanSearch.Detection;
using AggPanSearch.Models;
using AggPanSearch.PanTool.Probe;

namespace AggPanSearch.Web.Areas.UserFrontend.Services
{
    /// <summary>前端批量传入的一条待检测链接（兼容字符串与 {url,password} 对象两种入参形态）。</summary>
    public sealed class PanCheckLink
    {
        public string Url { get; set; } = "";
        public string Password { get; set; } = "";
    }

    /// <summary>单条链接检测结果。Valid 三态：true=有效(含需提取码)、false=失效、null=不确定/暂不支持。</summary>
    public sealed class PanLinkCheckResult
    {
        public string Url { get; set; } = "";
        public bool? Valid { get; set; }
        public string Message { get; set; } = "";
        public string Type { get; set; } = "";
    }

    /// <summary>
    /// 网盘分享链接有效性检测服务
    /// 按网盘类型逐平台探测（夸克/百度/阿里/UC/天翼/123/迅雷/115），
    /// 各平台协议实现已收敛到 PanTool.Probe，本服务只做类型分发与编排。
    /// 有效标准：能从官方公开接口或页面拿到具体资源元数据（分享名非空 / 文件数 &gt; 0 / 文件列表非空）。
    /// 注册为单例，内置进程内 TTL 缓存、在途请求合并（inflight dedup）与信号量并发限流。
    /// </summary>
    public sealed class PanLinkCheckService
    {
        private enum State
        {
            Ok,
            Bad,
            Locked,
            Unsupported,
            Uncertain,
        }

        private sealed class CacheEntry
        {
            public required State State { get; init; }
            public required string Summary { get; init; }
            public required DateTime ExpiresAt { get; init; }
        }

        private const int MaxConcurrency = 4;

        private readonly ConcurrentDictionary<string, CacheEntry> _cache = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, Task<PanLinkCheckResult>> _inflight = new(StringComparer.Ordinal);

        /// <summary>
        /// 批量并发检测。同批内相同链接由 TTL 缓存与在途合并去重，对外只放行 MaxConcurrency 个并发探测。
        /// </summary>
        /// <returns>逐条结果（顺序与入参一致），单条失败不影响其他链接。</returns>
        public async Task<List<PanLinkCheckResult>> CheckAsync(IReadOnlyList<PanCheckLink> links, CancellationToken ct = default)
        {
            if (links == null || links.Count == 0)
            {
                return new List<PanLinkCheckResult>();
            }

            using var gate = new SemaphoreSlim(MaxConcurrency);
            var tasks = new List<Task<PanLinkCheckResult>>(links.Count);
            foreach (var link in links)
            {
                tasks.Add(CheckOneGuardedAsync(link, gate, ct));
            }

            var results = await Task.WhenAll(tasks).ConfigureAwait(false);
            return results.ToList();
        }

        private async Task<PanLinkCheckResult> CheckOneGuardedAsync(PanCheckLink link, SemaphoreSlim gate, CancellationToken ct)
        {
            try
            {
                await gate.WaitAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return Build(link.Url, "", State.Uncertain, "检测已取消");
            }

            try
            {
                return await CheckOneAsync(link, ct).ConfigureAwait(false);
            }
            finally
            {
                gate.Release();
            }
        }

        private async Task<PanLinkCheckResult> CheckOneAsync(PanCheckLink link, CancellationToken ct)
        {
            var original = string.IsNullOrWhiteSpace(link.Url) ? "" : link.Url.Trim();
            if (original.Length == 0)
            {
                return Build(original, "", State.Uncertain, "链接为空");
            }

            var type = NetDiskDetector.GetLinkType(original);
            if (type == CloudTypes.Others)
            {
                return Build(original, "", State.Unsupported, "当前平台暂不支持检测");
            }
            if (type == CloudTypes.Mobile)
            {
                // 移动云盘需 AES 加密协议（caiyun.139.com），本期暂无密钥算法实现，留作扩展位
                return Build(original, type, State.Unsupported, "移动云盘暂不支持检测");
            }

            var normalized = NormalizeShareLink(original, link.Password, type);
            var password = ResolvePassword(original, link.Password, type);
            var key = BuildCacheKey(type, normalized, password);

            if (_cache.TryGetValue(key, out var cached) && cached.ExpiresAt > DateTime.UtcNow)
            {
                return Build(original, type, cached.State, cached.Summary);
            }
            _cache.TryRemove(key, out _);

            // 在途合并：同一 key 只发起一次真实探测，其他请求等待结果
            var task = _inflight.GetOrAdd(key, _ => RunCheckGuardedAsync(link, original, type, normalized, password, key, ct));
            try
            {
                return await task.ConfigureAwait(false);
            }
            finally
            {
                _inflight.TryRemove(key, out _);
            }
        }

        private async Task<PanLinkCheckResult> RunCheckGuardedAsync(PanCheckLink link, string original, string type,
            string normalized, string password, string cacheKey, CancellationToken ct)
        {
            try
            {
                var (state, summary) = await RunCheckAsync(original, type, normalized, password, ct).ConfigureAwait(false);
                _cache[cacheKey] = new CacheEntry
                {
                    State = state,
                    Summary = summary,
                    ExpiresAt = DateTime.UtcNow.Add(TtlFor(state)),
                };
                return Build(original, type, state, summary);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return Build(original, type, State.Uncertain, "检测已取消");
            }
            catch (Exception ex)
            {
                return Build(original, type, State.Uncertain, "检测失败：" + ex.Message);
            }
        }

        /// <summary>按网盘类型分发到 PanTool.Probe 探测器，统一异常兜底。</summary>
        private async Task<(State State, string Summary)> RunCheckAsync(string original, string type,
            string normalized, string password, CancellationToken ct)
        {
            try
            {
                var result = type switch
                {
                    CloudTypes.Quark => await QuarkShareProbe.ProbeAsync(normalized, password, ct).ConfigureAwait(false),
                    CloudTypes.Baidu => await BaiduShareProbe.ProbeAsync(normalized, password, ct).ConfigureAwait(false),
                    CloudTypes.Aliyun => await AliyunShareProbe.ProbeAsync(normalized, password, ct).ConfigureAwait(false),
                    CloudTypes.Uc => await UcShareProbe.ProbeAsync(normalized, password, ct).ConfigureAwait(false),
                    CloudTypes.Tianyi => await TianyiShareProbe.ProbeAsync(normalized, password, ct).ConfigureAwait(false),
                    CloudTypes.Pan123 => await Pan123ShareProbe.ProbeAsync(normalized, password, ct).ConfigureAwait(false),
                    CloudTypes.Xunlei => await XunleiShareProbe.ProbeAsync(normalized, password, ct).ConfigureAwait(false),
                    CloudTypes.Pan115 => await Pan115ShareProbe.ProbeAsync(normalized, password, ct).ConfigureAwait(false),
                    _ => new ShareProbeResult { State = ShareProbeState.Uncertain, Summary = "当前平台暂不支持检测" },
                };
                return (MapProbeState(result.State), result.Summary);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                return (State.Uncertain, "检测失败：" + ex.Message);
            }
        }

        private static State MapProbeState(ShareProbeState state) => state switch
        {
            ShareProbeState.Ok => State.Ok,
            ShareProbeState.Bad => State.Bad,
            ShareProbeState.Locked => State.Locked,
            _ => State.Uncertain,
        };

        private static PanLinkCheckResult Build(string originalUrl, string type, State state, string summary)
        {
            // locked 表示链接真实存在但需要提取码：Valid 仍为 true，不误杀可用链接
            bool? valid = state switch
            {
                State.Ok => true,
                State.Bad => false,
                State.Locked => true,
                _ => null,
            };
            return new PanLinkCheckResult { Url = originalUrl, Type = type, Valid = valid, Message = summary };
        }

        private static string BuildCacheKey(string type, string normalized, string password)
            => type + "|" + normalized + "|" + password;

        private static TimeSpan TtlFor(State state) => state switch
        {
            State.Ok or State.Unsupported => TimeSpan.FromHours(24),
            State.Bad => TimeSpan.FromHours(6),
            State.Locked => TimeSpan.FromHours(12),
            _ => TimeSpan.FromMinutes(30),
        };

        // ---- 链接标准化与密码提取 ----
        private static string NormalizeShareLink(string raw, string password, string type)
        {
            var url = NetDiskDetector.NormalizeUrl(raw);
            if (url.Length == 0)
            {
                return "";
            }
            // host 统一小写，避免缓存键大小写分叉导致重复探测
            url = Regex.Replace(url, @"^(https?://)([^/]+)",
                m => m.Groups[1].Value + m.Groups[2].Value.ToLowerInvariant(), RegexOptions.IgnoreCase);
            // 百度/夸克/UC 注入 pwd 参数，让缓存键带上密码差异
            if (password.Length > 0 && (type == CloudTypes.Baidu || type == CloudTypes.Quark || type == CloudTypes.Uc))
            {
                if (!Regex.IsMatch(url, @"[?&#]pwd=", RegexOptions.IgnoreCase))
                {
                    url += (url.Contains('?') ? "&" : "?") + "pwd=" + Uri.EscapeDataString(password);
                }
            }
            return url;
        }

        private static string ResolvePassword(string rawUrl, string explicitPassword, string type)
        {
            if (!string.IsNullOrWhiteSpace(explicitPassword))
            {
                return explicitPassword.Trim();
            }
            // 从 URL 内嵌的 pwd=/password=/编码访问码 中提取
            return NetDiskDetector.ExtractPassword("", rawUrl);
        }
    }
}
