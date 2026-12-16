using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using AggPanSearch.Util;
using AggPanSearch.Business.PanManage;
using AggPanSearch.Entity.PanManage;

namespace AggPanSearch.Web.Controllers
{
    /// <summary>
    /// 描 述：短链接跳转控制器（公开访问，无需登录）
    /// 地址：https://{域名}/quark/{share标识}
    /// </summary>
    public class QuarkShortUrlController : Controller
    {
        private PanShortUrlBLL panShortUrlBLL = new PanShortUrlBLL();
        private PanShortUrlViewStatBLL panShortUrlViewStatBLL = new PanShortUrlViewStatBLL();

        /// <summary>浏览次数防刷字典：key=短链码|客户端IP，value=最近一次计数时间。</summary>
        private static readonly ConcurrentDictionary<string, DateTime> LastClick =
            new ConcurrentDictionary<string, DateTime>(StringComparer.Ordinal);

        /// <summary>防刷时间窗：窗口内同一 IP 对同一短链的重复点击只计一次浏览次数。</summary>
        private static readonly TimeSpan ViewClickWindow = TimeSpan.FromHours(1);

        /// <summary>防刷字典超过该数量后惰性清理过期项，避免长期运行内存膨胀。</summary>
        private const int ViewClickCacheMax = 10000;

        /// <summary>移动端 User-Agent 关键词（手机 / 平板 / 微信等内置浏览器）</summary>
        private static readonly string[] MobileUserAgentKeywords =
        {
            "Android", "iPhone", "iPad", "iPod", "Mobile", "Windows Phone",
            "BlackBerry", "Opera Mini", "HarmonyOS", "MicroMessenger"
        };

        /// <summary>电脑端 User-Agent 关键词（Windows / macOS / Linux 桌面浏览器）</summary>
        private static readonly string[] DesktopUserAgentKeywords =
        {
            "Windows NT", "Macintosh", "X11", "CrOS", "Linux"
        };

        /// <summary>
        /// 短链接访问入口：AutoRedirect=1 时 302 直接跳转到原网盘链接；AutoRedirect=0（或未设置）时返回中转页，1500 毫秒后自动跳转到原网盘链接。
        /// </summary>
        [HttpGet]
        [Route("quark/{shortKey}")]
        public async Task<IActionResult> Jump(string shortKey)
        {
            if (string.IsNullOrWhiteSpace(shortKey))
            {
                return NotFoundPage("短链接为空");
            }

            PanShortUrlEntity entity = await panShortUrlBLL.GetEntityByShortKey(shortKey);
            if (entity == null || string.IsNullOrWhiteSpace(entity.NetdiskUrl))
            {
                return NotFoundPage("短链接不存在或已失效");
            }

            // 有效点击才累计浏览次数与每日浏览统计；防刷窗口内重复点击不计数（计数失败不影响跳转）
            await CountView(entity);

            // 必须禁止缓存，否则浏览器/CDN 缓存会导致跳转不执行、浏览计数丢失
            Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
            Response.Headers["Pragma"] = "no-cache";

            // 自动跳转：直接 302 到原网盘链接，不经过中转页
            if (entity.AutoRedirect == 1)
            {
                return Redirect(entity.NetdiskUrl);
            }

            // 手动跳转：返回 200 中转页，由页面脚本 1500 毫秒后跳转到原网盘链接
            return Content(BuildTransferPage(entity), "text/html", Encoding.UTF8);
        }

        /// <summary>生成的短链接不存在时返回的提示页。</summary>
        private IActionResult NotFoundPage(string message)
        {
            string html = BuildSimplePage(
                "短链接无效",
                "<p>您访问的短链接" + EscapeHtml(message) + "。</p>" +
                "<p><a href=\"/\" style=\"color:#1a73e8;\">返回首页</a></p>");
            return Content(html, "text/html", Encoding.UTF8);
        }

        /// <summary>自动跳转中转页：显示一行文字「正在跳转到夸克网盘」，1500 毫秒后跳转到原网盘链接。</summary>
        private string BuildTransferPage(PanShortUrlEntity entity)
        {
            // 原网盘链接转义后写入 href，同时作为无 JS / 脚本被拦截时的可点击兜底入口
            string netdiskUrl = EscapeHtml(entity.NetdiskUrl);

            return "<!DOCTYPE html>" +
                   "<html lang=\"zh-CN\">" +
                   "<head>" +
                   "<meta charset=\"utf-8\">" +
                   "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">" +
                   "<meta name=\"robots\" content=\"noindex,nofollow\">" +
                   "<title>正在跳转到夸克网盘</title>" +
                   "<style>" +
                   "html,body{height:100%;}" +
                   "body{margin:0;padding:24px;box-sizing:border-box;display:flex;align-items:center;justify-content:center;font-family:'Microsoft YaHei','PingFang SC',sans-serif;background:#f5f7fa;color:#333;}" +
                   ".box{width:100%;max-width:560px;background:#fff;border-radius:12px;box-shadow:0 4px 20px rgba(0,0,0,.08);padding:44px 24px;text-align:center;animation:fade-in .3s ease-out;}" +
                   ".tip{margin:0;font-size:16px;line-height:1.6;}" +
                   ".tip a{color:#1a73e8;text-decoration:none;}" +
                   ".tip a:hover{text-decoration:underline;}" +
                   "@keyframes fade-in{from{opacity:0;transform:translateY(8px);}to{opacity:1;transform:none;}}" +
                   "</style>" +
                   "</head>" +
                   "<body>" +
                   "<div class=\"box\">" +
                   "<p class=\"tip\"><a id=\"jumpLink\" href=\"" + netdiskUrl + "\">正在跳转到夸克网盘</a></p>" +
                   "</div>" +
                   "<script>" +
                   "(function(){var link=document.getElementById('jumpLink');if(!link){return;}" +
                   "setTimeout(function(){window.location.replace(link.href);},1500);})();" +
                   "</script>" +
                   "</body>" +
                   "</html>";
        }

        /// <summary>通用简单页面。</summary>
        private string BuildSimplePage(string title, string body)
        {
            return "<!DOCTYPE html>" +
                   "<html lang=\"zh-CN\">" +
                   "<head>" +
                   "<meta charset=\"utf-8\">" +
                   "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">" +
                   "<title>" + title + "</title>" +
                   "<style>" +
                   "body{margin:0;padding:0;font-family:'Microsoft YaHei','PingFang SC',sans-serif;background:#f5f7fa;color:#333;}" +
                   ".box{max-width:560px;margin:20vh auto;background:#fff;border-radius:12px;box-shadow:0 4px 20px rgba(0,0,0,.08);padding:40px 32px;text-align:center;}" +
                   "h1{font-size:20px;margin:0 0 16px;}" +
                   "p{font-size:14px;color:#666;line-height:1.8;}" +
                   "a{color:#1a73e8;text-decoration:none;}" +
                   "</style>" +
                   "</head>" +
                   "<body><div class=\"box\"><h1>" + title + "</h1>" + body + "</div></body></html>";
        }

        /// <summary>对输出到 HTML 的文本做转义，防止恶意短链内容注入脚本。</summary>
        private string EscapeHtml(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return "";
            }
            return text
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;")
                .Replace("\"", "&quot;")
                .Replace("'", "&#39;");
        }

        /// <summary>浏览次数与每日浏览统计累加（带防刷去重）；失败仅记录日志，不影响跳转。</summary>
        private async Task CountView(PanShortUrlEntity entity)
        {
            if (entity == null || string.IsNullOrWhiteSpace(entity.ShortKey) || (entity.Id ?? 0) <= 0)
            {
                return;
            }
            try
            {
                string ip = NetHelper.Ip;
                if (string.IsNullOrWhiteSpace(ip))
                {
                    ip = "unknown";
                }
                string key = entity.ShortKey + "|" + ip;
                if (ShouldCountView(key))
                {
                    await panShortUrlBLL.IncreaseViewTimes(entity.Id.Value);
                    // 按客户端类型累加当日浏览数量（失败在 BLL 内捕获，不影响上方浏览次数）
                    int clientType = ResolveClientType(GetUserAgent());
                    await panShortUrlViewStatBLL.IncreaseViewStat(
                        entity.Id.Value, entity.ShortKey, entity.ResourceName, clientType);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
            }
        }

        /// <summary>取当前请求的 User-Agent（缺失时返回空串）。</summary>
        private string GetUserAgent()
        {
            try
            {
                return Request?.Headers["User-Agent"].ToString() ?? string.Empty;
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                return string.Empty;
            }
        }

        /// <summary>按 User-Agent 判定客户端类型：电脑版微信优先，其余按移动端/电脑端关键词，未识别为未知。</summary>
        private static int ResolveClientType(string userAgent)
        {
            if (string.IsNullOrWhiteSpace(userAgent))
            {
                return ShortUrlClientType.Unknown;
            }
            // 电脑版微信内置浏览器同时含 MicroMessenger 与 WindowsWechat/MacWechat，需先判电脑端
            if (userAgent.IndexOf("WindowsWechat", StringComparison.OrdinalIgnoreCase) >= 0
                || userAgent.IndexOf("MacWechat", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ShortUrlClientType.Desktop;
            }
            foreach (string keyword in MobileUserAgentKeywords)
            {
                if (userAgent.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ShortUrlClientType.Mobile;
                }
            }
            foreach (string keyword in DesktopUserAgentKeywords)
            {
                if (userAgent.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ShortUrlClientType.Desktop;
                }
            }
            return ShortUrlClientType.Unknown;
        }

        /// <summary>返回 true 表示本次点击应计数（未命中或已过防刷窗口），并刷新字典时间戳。</summary>
        private static bool ShouldCountView(string key)
        {
            DateTime now = DateTime.Now;
            if (LastClick.TryGetValue(key, out DateTime lastClick))
            {
                // 窗口内重复点击：不计数
                if (now - lastClick < ViewClickWindow)
                {
                    return false;
                }
                // 已过窗口：刷新时间戳并计数
                LastClick[key] = now;
            }
            else
            {
                // 首次点击：TryAdd 保证并发下仅一个请求写入并计数
                if (!LastClick.TryAdd(key, now))
                {
                    return false;
                }
            }
            TryTrimCache();
            return true;
        }

        /// <summary>字典过大时惰性清理过期条目，防止内存无限增长。</summary>
        private static void TryTrimCache()
        {
            if (LastClick.Count <= ViewClickCacheMax)
            {
                return;
            }
            DateTime threshold = DateTime.Now.Subtract(ViewClickWindow);
            foreach (KeyValuePair<string, DateTime> pair in LastClick)
            {
                if (pair.Value < threshold)
                {
                    LastClick.TryRemove(pair.Key, out _);
                }
            }
        }
    }
}