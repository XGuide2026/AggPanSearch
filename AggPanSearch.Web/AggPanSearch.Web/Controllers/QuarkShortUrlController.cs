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
        /// 短链接访问入口，按跳转模式分发：
        /// 1=自动跳转：302 直接跳转到原网盘链接，不经过中转页；
        /// 0=中转页跳转：返回中转页，1500 毫秒后自动跳转原链接；
        /// 2=推特短链接跳转：PC 端进现有中转页，移动端/未知客户端进推特跳转中转页。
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

            // 自动跳转模式：直接 302 到原网盘链接，不经过中转页
            if (entity.AutoRedirect == PanShortUrlEntity.JumpModeDirect)
            {
                return Redirect(entity.NetdiskUrl);
            }

            // 推特短链接跳转模式：PC 端进现有中转页，移动端/未知客户端进推特跳转中转页
            if (entity.AutoRedirect == PanShortUrlEntity.JumpModeTwitter)
            {
                int clientType = ResolveClientType(GetUserAgent());
                if (clientType == ShortUrlClientType.Desktop)
                {
                    return Content(BuildTransferPage(entity), "text/html", Encoding.UTF8);
                }
                // 移动端 / 未知客户端：进推特跳转中转页
                return Content(BuildTwitterTransferPage(entity), "text/html", Encoding.UTF8);
            }

            // 其余（0=中转页跳转 或未设置）：返回 200 中转页，由页面脚本 1500 毫秒后跳转到原网盘链接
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

        /// <summary>
        /// 推特跳转中转页：面向移动端 / 未知客户端打开的夸克网盘引导页。
        /// 页面水平垂直居中（宽 80%、高 60%），提供「打开夸克App」（静默复制网盘链接后先尝试 quark:// 唤起，未唤起兜底跳转网页版）
        /// 与「复制链接」（带成功/失败提示）两条路径。
        /// </summary>
        private string BuildTwitterTransferPage(PanShortUrlEntity entity)
        {
            // 原网盘链接转义后写入 href / input value / JS，防止注入脚本
            string netdiskUrl = EscapeHtml(entity.NetdiskUrl);

            return "<!DOCTYPE html>" +
                   "<html lang=\"zh-CN\">" +
                   "<head>" +
                   "<meta charset=\"utf-8\">" +
                   "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">" +
                   "<meta name=\"robots\" content=\"noindex,nofollow\">" +
                   "<title>夸克网盘资源</title>" +
                   "<style>" +
                   "html,body{height:100%;}" +
                   "body{margin:0;box-sizing:border-box;display:flex;align-items:center;justify-content:center;font-family:'PingFang SC','Microsoft YaHei',-apple-system,sans-serif;background:linear-gradient(160deg,#eef3ff 0%,#f7faff 45%,#eaf0ff 100%);color:#1a1a2e;}" +
                   ".card{width:80vw;height:60vh;min-height:480px;max-width:520px;max-height:760px;background:#fff;border-radius:20px;box-shadow:0 16px 48px rgba(54,98,245,.14);padding:20px 30px;box-sizing:border-box;display:flex;flex-direction:column;animation:card-in .45s ease-out;}" +
                   ".brand{display:flex;align-items:center;justify-content:center;gap:10px;margin:4px 0 8px;}" +
                   ".brand img{width:34px;height:34px;border-radius:8px;object-fit:cover;}" +
                   ".brand h1{margin:0;font-size:20px;font-weight:600;color:#1a1a2e;}" +
                   ".section{flex:1;display:flex;flex-direction:column;justify-content:center;}" +
                   ".section h2{margin:0 0 8px;font-size:16px;font-weight:500;color:#1a1a2e;}" +
                   ".desc{margin:0 0 18px;font-size:13px;line-height:1.7;color:#666;}" +
                   ".btn{display:block;width:100%;height:50px;border:0;border-radius:12px;font-size:16px;font-weight:500;cursor:pointer;transition:transform .15s,box-shadow .15s,filter .15s;-webkit-tap-highlight-color:transparent;}" +
                   ".btn:active{transform:scale(.97);}" +
                   ".btn-primary{background:linear-gradient(135deg,#3662f5,#4a7cff);color:#fff;box-shadow:0 8px 20px rgba(54,98,245,.32);}" +
                   ".btn-primary:hover{box-shadow:0 10px 24px rgba(54,98,245,.42);filter:brightness(1.04);}" +
                   ".link-row{display:flex;flex-direction:column;gap:10px;}" +
                   ".link-row input{width:100%;min-width:0;height:46px;padding:0 12px;border:1px solid #dde3f2;border-radius:10px;font-size:13px;color:#333;background:#f6f8ff;outline:none;box-sizing:border-box;}" +
                   ".btn-copy{width:100%;height:46px;border:1px solid #3662f5;border-radius:10px;background:#fff;color:#3662f5;font-size:14px;font-weight:500;cursor:pointer;transition:transform .15s,background .15s,color .15s;-webkit-tap-highlight-color:transparent;}" +
                   ".btn-copy:active{transform:scale(.96);}" +
                   ".btn-copy.copied{background:#16a34a;border-color:#16a34a;color:#fff;}" +
                   ".tip{margin:14px 0 2px;padding:12px;border-radius:10px;background:#fff7ed;font-size:12px;line-height:1.7;color:#9a6a2f;text-align:center;}" +
                   ".toast{position:fixed;left:50%;bottom:96px;transform:translateX(-50%) translateY(12px);background:rgba(22,163,74,.95);color:#fff;padding:10px 20px;border-radius:999px;font-size:13px;opacity:0;pointer-events:none;transition:opacity .3s,transform .3s;z-index:9;}" +
                   ".toast.show{opacity:1;transform:translateX(-50%) translateY(0);}" +
                   "@keyframes card-in{from{opacity:0;transform:translateY(16px) scale(.98);}to{opacity:1;transform:none;}}" +
                   "</style>" +
                   "</head>" +
                   "<body>" +
                   "<div class=\"card\">" +
                   "<div class=\"brand\">" +
                   "<img src=\"/userfrontend/images/pan/quark.png\" alt=\"夸克网盘\">" +
                   "<h1>夸克网盘资源</h1>" +
                   "</div>" +
                   "<div class=\"section\">" +
                   "<h2>打开资源</h2>" +
                   "<p class=\"desc\">点击按钮唤起夸克并自动跳转。若未打开，请复制链接到浏览器自行打开。</p>" +
                   "<button id=\"openBtn\" class=\"btn btn-primary\" type=\"button\">打开夸克App</button>" +
                   "</div>" +
                   "<div class=\"section\">" +
                   "<h2>复制网盘链接</h2>" +
                   "<div class=\"link-row\">" +
                   "<input id=\"quarkUrl\" type=\"text\" readonly value=\"" + netdiskUrl + "\">" +
                   "<button id=\"copyBtn\" class=\"btn-copy\" type=\"button\">复制链接</button>" +
                   "</div>" +
                   "</div>" +
                   "<p class=\"tip\">打开App没反应?也可以复制夸克链接，再用Safari、Chrome或夸克APP打开。</p>" +
                   "</div>" +
                   "<div id=\"toast\" class=\"toast\">复制成功</div>" +
                   "<script>" +
                   "(function(){" +
                   "var linkInput=document.getElementById('quarkUrl');" +
                   "var openBtn=document.getElementById('openBtn');" +
                   "var copyBtn=document.getElementById('copyBtn');" +
                   "var toast=document.getElementById('toast');" +
                   "function getUrl(){return (linkInput&&linkInput.value?linkInput.value:'').trim();}" +
                   // 静默复制：不弹提示、不改按钮文案与样式，成功失败都不反馈（供「打开夸克App」使用）
                   "function copyUrlSilent(text){" +
                   "if(!text){return;}" +
                   "var ta=document.createElement('textarea');ta.value=text;ta.setAttribute('readonly','');ta.style.position='fixed';ta.style.top='0';ta.style.left='0';ta.style.opacity='0';document.body.appendChild(ta);" +
                   // 用户手势同步栈内先复制，跳转中断也不影响结果；失败静默忽略
                   "try{ta.select();if(ta.setSelectionRange){ta.setSelectionRange(0,text.length);}document.execCommand('copy');}catch(e){}" +
                   "if(ta.parentNode){ta.parentNode.removeChild(ta);}" +
                   // 再尝试异步剪贴板 API 兜底（部分浏览器拒同步复制），失败静默忽略
                   "try{if(navigator.clipboard&&navigator.clipboard.writeText){navigator.clipboard.writeText(text).catch(function(){});}}catch(e){}" +
                   "}" +
                   "var appOpened=false;var fallbackTimer=null;" +
                   "function initAppFallback(){appOpened=false;if(fallbackTimer)clearTimeout(fallbackTimer);" +
                   "fallbackTimer=setTimeout(function(){if(window.document.hidden===false&&!appOpened){window.location.href=getUrl();}},1500);}" +
                   "if(openBtn){openBtn.addEventListener('click',function(){" +
                   "var url=getUrl();if(!url){return;}" +
                   // 复制必须先于跳转执行，跳转后页面被挂起会导致后续代码不执行
                   "copyUrlSilent(url);" +
                   "initAppFallback();" +
                   "if(/quark:\\/\\//i.test(url)){window.location.href=url;}else{window.location.href='quark://';}" +
                   "});}" +
                   "document.addEventListener('visibilitychange',function(){if(document.hidden){appOpened=true;}});" +
                   "window.addEventListener('blur',function(){appOpened=true;});" +
                   "if(copyBtn){copyBtn.addEventListener('click',function(){" +
                   "var url=getUrl();if(!url){return;}" +
                   "function done(){if(copyBtn)copyBtn.classList.add('copied');" +
                   "if(copyBtn)copyBtn.textContent='已复制';" +
                   "if(toast){toast.classList.add('show');setTimeout(function(){if(toast)toast.classList.remove('show');},1800);}}" +
                   "if(navigator.clipboard&&navigator.clipboard.writeText){navigator.clipboard.writeText(url).then(done,function(){fallbackCopy(url);});}" +
                   "else{fallbackCopy(url);}" +
                   "});}" +
                   "function fallbackCopy(text){var ta=document.createElement('textarea');ta.value=text;ta.style.position='fixed';ta.style.opacity='0';document.body.appendChild(ta);ta.select();" +
                   "try{document.execCommand('copy');done();}catch(e){if(toast){toast.textContent='复制失败，请长按输入框手动复制';toast.classList.add('show');setTimeout(function(){if(toast)toast.classList.remove('show');},2200);}}" +
                   "document.body.removeChild(ta);}" +
                   "})();" +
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