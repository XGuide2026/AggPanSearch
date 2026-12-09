using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using AggPanSearch.Business.PanManage;
using AggPanSearch.Business.PanManage.Quark;
using AggPanSearch.Entity.PanManage;
using AggPanSearch.Model.Param.PanManage;
using AggPanSearch.Service.PanManage;
using AggPanSearch.Util;
using AggPanSearch.Util.Model;
using AggPanSearch.Web.Areas.UserFrontend.Models;
using AggPanSearch.Web.Areas.UserFrontend.Services;
using AggPanSearch.Web.Controllers;

namespace AggPanSearch.Web.Areas.Console.Controllers
{
    /// <summary>
    /// 描 述：前台"新人快速冷启动"页面（/console/start）。
    /// 面向刚成为团队下级的新人，说明如何快速达标、开通会员与扩容，
    /// 与"下级查询"（/console/invite）同属拉新流程的三个环节。
    /// </summary>
    [Area("Console")]
    public class StartController : Controller
    {
        /// <summary>验证码 Session 键，与"下级查询"页 InviteCaptchaCode 隔离</summary>
        private const string StartCaptchaSessionKey = "StartCookieCaptchaCode";

        /// <summary>"一键搭建静态资源站点"面板验证码 Session 键，与上传面板验证码隔离（互相不顶掉）</summary>
        private const string StartSiteCaptchaSessionKey = "StartSiteCaptchaCode";

        /// <summary>"一键转存并分享"面板验证码 Session 键，与其他面板验证码隔离</summary>
        private const string StartTransferCaptchaSessionKey = "StartTransferCaptchaCode";

        /// <summary>名称最大长度（与 pan_invitecookie.Name 列长度一致，前端 maxlength=20）</summary>
        private const int MaxNameLength = 20;

        /// <summary>手机号正则：1 开头、第二位 3-9、共 11 位（与"下级查询"页前后端校验规则一致）</summary>
        private const string MobilePattern = @"^1[3-9]\d{9}$";

        /// <summary>Cookie 最大长度（网盘 Cookie 一般在 1~4KB 之间，留足冗余）</summary>
        private const int MaxCookieLength = 8192;

        /// <summary>站点主题归一化：把前端传来的主题名映射到合法值，非法/缺失回退默认。</summary>
        private static string NormalizeTheme(string theme)
        {
            string t = (theme ?? string.Empty).Trim().ToLowerInvariant();
            foreach (string name in StaticSiteCss.ThemeNames)
            {
                if (string.Equals(t, name, StringComparison.Ordinal))
                {
                    return name;
                }
            }
            return StaticSiteCss.DefaultTheme;
        }

        private readonly IUserFrontendService _service;

        public StartController(IUserFrontendService service)
        {
            _service = service;
        }

        private SiteConfig Config => _service.GetConfig();

        /// <summary>新人快速冷启动页面（短路由 /console/start，长路由兼容保留）。</summary>
        [HttpGet]
        [Route("console/start")]
        [Route("Console/Start/Index")]
        public IActionResult Index()
        {
            SiteConfig config = Config;
            ViewData["Config"] = config;
            ViewData["IsHome"] = false;
            ViewData["Keyword"] = "";
            ViewData["Title"] = "新人快速冷启动 - " + config.AppName;
            ViewData["SeoTitle"] = "新人快速冷启动 - " + config.AppName;
            // 屏蔽 SEO：与"下级查询"页一致，不设 CanonicalPath / OgImage，避免生成指向本页的规范链接与分享图
            ViewData["RobotsMeta"] = "noindex, nofollow";
            ViewData["CanonicalPath"] = null;
            return View();
        }

        /// <summary>
        /// 验证码图片接口（GET /console/start/captcha）：算术验证码（图片显示算式、输入结果）。
        /// Session 存 int 结果（SessionHelper 走 JSON 序列化，存 string 会带引号）。
        /// </summary>
        [HttpGet]
        [Route("console/start/captcha")]
        [SupportedOSPlatform("windows")]
        public IActionResult Captcha()
        {
            Tuple<string, int> captchaCode = CaptchaHelper.GetCaptchaCode();
            byte[] bytes = CaptchaHelper.CreateCaptchaImage(captchaCode.Item1);
            new SessionHelper().WriteSession(StartCaptchaSessionKey, captchaCode.Item2);
            Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
            return File(bytes, "image/jpeg");
        }

        /// <summary>
        /// AJAX 上传网盘 Cookie（POST /console/start/uploadcookie）。
        /// 校验顺序：手机号（必须为"下级查询"页验证成功的下级手机号）/名称（必填）/名称长度/Cookie 长度 → 验证码（一次性）→ 落库（Cookie 加密存储）。
        /// 说明：网盘类型固定为夸克（服务端写死，不信任前端传值）；导出选项已下线，两个导出标记固定为"否"；
        /// Cookie 属敏感凭据，落库前加密，任何失败分支都不回显 Cookie 内容。
        /// </summary>
        [HttpPost]
        [Route("console/start/uploadcookie")]
        public async Task<IActionResult> UploadCookie(string name, string mobile, string cookie, string captcha)
        {
            name = (name ?? "").Trim();
            mobile = (mobile ?? "").Trim();
            cookie = (cookie ?? "").Trim();
            captcha = (captcha ?? "").Trim();

            // 手机号：必须是"下级查询"页验证成功、命中下级的手机号（前台只读回填，服务端同样校验格式）
            if (mobile.Length == 0)
            {
                return Json(new { success = false, msg = "请先验证邀请是否成功" });
            }
            if (!Regex.IsMatch(mobile, MobilePattern))
            {
                return Json(new { success = false, msg = "手机号格式不正确，请重新验证邀请" });
            }
            if (name.Length == 0)
            {
                return Json(new { success = false, msg = "请填写名称" });
            }
            if (name.Length > MaxNameLength)
            {
                return Json(new { success = false, msg = "名称不能超过 " + MaxNameLength + " 个字符" });
            }
            if (cookie.Length == 0)
            {
                return Json(new { success = false, msg = "请填写网盘Cookie" });
            }
            if (cookie.Length > MaxCookieLength)
            {
                return Json(new { success = false, msg = "网盘Cookie过长，请检查是否粘贴完整" });
            }

            // 网盘类型：当前仅支持夸克，由服务端固定，前端不可修改
            string panTypeText = PanCloudTypeRegistry.Quark.Text;

            // 验证码一次性：无论校验是否通过都从 Session 移除，避免重复提交
            SessionHelper session = new SessionHelper();
            string sessionCode = session.GetSession(StartCaptchaSessionKey);
            session.RemoveSession(StartCaptchaSessionKey);
            if (captcha.Length == 0)
            {
                return Json(new { success = false, msg = "请填写验证码" });
            }
            if (string.IsNullOrEmpty(sessionCode))
            {
                return Json(new { success = false, msg = "验证码已失效，请刷新验证码后重试" });
            }
            if (!string.Equals(captcha, sessionCode, StringComparison.OrdinalIgnoreCase))
            {
                return Json(new { success = false, msg = "验证码错误，请重新输入" });
            }

            // 导出选项已下线：静态站点 / 资源表格两个标记固定为"否"
            TData obj = await new PanInviteExportBLL().AddExport(name, mobile, cookie, panTypeText, false, false, NetHelper.Ip);
            if (obj.Tag != 1)
            {
                // 不回显内部异常细节，避免把表结构/连接错误暴露给前台
                LogHelper.Error(new Exception("上传网盘Cookie失败：" + obj.Message));
                return Json(new { success = false, msg = "上传失败，请稍后重试" });
            }
            return Json(new { success = true, msg = "上传成功" });
        }

        /// <summary>
        /// "一键搭建静态资源站点"面板验证码图片接口（GET /console/start/sitecaptcha）。
        /// 与上传面板验证码使用不同的 Session 键，两个面板可各自独立刷新、互不影响。
        /// </summary>
        [HttpGet]
        [Route("console/start/sitecaptcha")]
        [SupportedOSPlatform("windows")]
        public IActionResult SiteCaptcha()
        {
            Tuple<string, int> captchaCode = CaptchaHelper.GetCaptchaCode();
            byte[] bytes = CaptchaHelper.CreateCaptchaImage(captchaCode.Item1);
            new SessionHelper().WriteSession(StartSiteCaptchaSessionKey, captchaCode.Item2);
            Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
            return File(bytes, "image/jpeg");
        }

        /// <summary>
        /// "一键转存并分享"面板验证码图片接口（GET /console/start/transfercaptcha）。
        /// 独立 Session 键，与上传面板、搭建站点面板的验证码互不影响。
        /// </summary>
        [HttpGet]
        [Route("console/start/transfercaptcha")]
        [SupportedOSPlatform("windows")]
        public IActionResult TransferCaptcha()
        {
            Tuple<string, int> captchaCode = CaptchaHelper.GetCaptchaCode();
            byte[] bytes = CaptchaHelper.CreateCaptchaImage(captchaCode.Item1);
            new SessionHelper().WriteSession(StartTransferCaptchaSessionKey, captchaCode.Item2);
            Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
            return File(bytes, "image/jpeg");
        }

        /// <summary>
        /// 「一键转存并分享」面板的"检查分类"（POST /console/start/checkfolder）。
        /// 校验顺序：验证码（一次性，Session 键与本面板独立）→ 参数（手机号/记录 id）→
        /// 用所选网盘Cookie读取网盘根目录是否存在「采集资源」文件夹 →
        /// 读取「采集资源」下的子文件夹并与后台「资源分类」名称比对，缺失则检查失败。
        /// 任何失败分支都不回显 Cookie 内容。
        /// </summary>
        [HttpPost]
        [Route("console/start/checkfolder")]
        public async Task<IActionResult> CheckFolder(string captcha, string mobile, string cookieId)
        {
            captcha = (captcha ?? "").Trim();
            mobile = (mobile ?? "").Trim();
            cookieId = (cookieId ?? "").Trim();

            // 验证码一次性：无论校验是否通过都从 Session 移除，避免缓存图片 + 会话残留被复用
            SessionHelper session = new SessionHelper();
            string sessionCode = session.GetSession(StartTransferCaptchaSessionKey);
            session.RemoveSession(StartTransferCaptchaSessionKey);

            if (captcha.Length == 0)
            {
                return Json(new { success = false, msg = "请填写验证码" });
            }
            if (string.IsNullOrEmpty(sessionCode))
            {
                return Json(new { success = false, msg = "验证码已失效，请刷新验证码后重试" });
            }
            if (!string.Equals(captcha, sessionCode, StringComparison.OrdinalIgnoreCase))
            {
                return Json(new { success = false, msg = "验证码错误" });
            }

            if (mobile.Length == 0)
            {
                return Json(new { success = false, msg = "请先在「下级查询」页验证邀请成功" });
            }
            if (!Regex.IsMatch(mobile, MobilePattern))
            {
                return Json(new { success = false, msg = "手机号格式不正确，请重新验证邀请" });
            }
            if (!long.TryParse(cookieId, out long recordId) || recordId <= 0)
            {
                return Json(new { success = false, msg = "请选择要使用的网盘Cookie" });
            }

            QuarkFolderCheckResult check;
            try
            {
                check = await new QuarkFolderCheckService().CheckAsync(recordId, mobile, HttpContext.RequestAborted);
            }
            catch (Exception ex)
            {
                // 不回显内部异常细节，避免暴露表结构/连接信息
                LogHelper.Error(ex);
                return Json(new { success = false, msg = "检查失败，请稍后重试" });
            }

            if (!check.Success)
            {
                return Json(new
                {
                    success = false,
                    msg = check.Message,
                    folderCount = check.FolderCount,
                    missing = check.Missing,
                });
            }

            return Json(new
            {
                success = true,
                msg = check.Message,
                folderCount = check.FolderCount,
                categories = check.Categories,
                missing = check.Missing,
            });
        }

        /// <summary>
        /// 已提交的网盘Cookie列表（GET /console/start/cookielist?mobile=xxx）。
        /// 前台"一键搭建静态资源站点"面板的网盘Cookie下拉框数据源：
        /// 按用户标识（Mobile 列，即"下级查询"页验证成功并提交记录时下级手机号）检索该用户已提交的记录，
        /// 只返回记录 id、名称、手机号、网盘类型与上传时间，**不返回 Cookie 密文或明文**。
        /// </summary>
        [HttpGet]
        [Route("console/start/cookielist")]
        public async Task<IActionResult> CookieList(string mobile)
        {
            mobile = (mobile ?? "").Trim();
            if (mobile.Length == 0)
            {
                return Json(new { success = false, msg = "请先填写手机号", list = new List<object>() });
            }
            if (mobile.Length > MaxNameLength)
            {
                return Json(new { success = false, msg = "手机号不能超过 " + MaxNameLength + " 个字符", list = new List<object>() });
            }

            TData<List<PanInviteExportEntity>> obj = await new PanInviteExportBLL().GetListByMobile(mobile, 20);
            if (obj.Tag != 1)
            {
                LogHelper.Error(new Exception("查询网盘Cookie列表失败：" + obj.Message));
                return Json(new { success = false, msg = "查询失败，请稍后重试", list = new List<object>() });
            }

            List<object> list = (obj.Data ?? new List<PanInviteExportEntity>()).Select(t => (object)new
            {
                // 主键为雪花ID（19位），超出 JS Number 安全整数范围，
                // 必须以字符串下发，否则前端会精度丢失导致按 id 查不到记录
                id = t.Id.HasValue ? t.Id.Value.ToString() : "",
                // 名称：用户自定义名称，未填写时回退显示手机号
                name = string.IsNullOrWhiteSpace(t.Name) ? t.Mobile : t.Name,
                mobile = t.Mobile,
                panType = t.PanType,
                createTime = t.CreateTime.HasValue ? t.CreateTime.Value.ToString("yyyy-MM-dd HH:mm") : ""
            }).ToList();

            return Json(new { success = true, msg = "获取成功", list = list });
        }

        /// <summary>
        /// 「一键搭建静态资源站点」面板的"开始搭建"（POST /console/start/buildsite）。
        /// 校验顺序：验证码（一次性）→ 手机号格式 → 网盘Cookie记录（存在且归属当前手机号）→
        /// 站点名称 → 解密 Cookie → 调静态站点搭建服务（当前托管通道未配置时仅受理，返回 pending 状态）。
        /// 任何失败分支都不回显 Cookie 内容。
        /// </summary>
        [HttpPost]
        [Route("console/start/buildsite")]
        public async Task<IActionResult> BuildSite(string captcha, string mobile, string cookieId, string siteName, string theme, string showCat)
        {
            captcha = (captcha ?? "").Trim();
            mobile = (mobile ?? "").Trim();
            cookieId = (cookieId ?? "").Trim();
            siteName = (siteName ?? "").Trim();
            theme = NormalizeTheme(theme);
            bool hideEmptyCategories = string.Equals(showCat, "nonEmpty", StringComparison.OrdinalIgnoreCase);

            // 验证码一次性：无论校验是否通过都从 Session 移除，避免缓存图片 + 会话残留被复用
            SessionHelper session = new SessionHelper();
            string sessionCode = session.GetSession(StartSiteCaptchaSessionKey);
            session.RemoveSession(StartSiteCaptchaSessionKey);

            if (captcha.Length == 0)
            {
                return Json(new { success = false, msg = "请填写验证码" });
            }
            if (string.IsNullOrEmpty(sessionCode))
            {
                return Json(new { success = false, msg = "验证码已失效，请刷新验证码后重试" });
            }
            if (!string.Equals(captcha, sessionCode, StringComparison.OrdinalIgnoreCase))
            {
                return Json(new { success = false, msg = "验证码错误" });
            }

            if (mobile.Length == 0)
            {
                return Json(new { success = false, msg = "请填写手机号" });
            }
            if (!Regex.IsMatch(mobile, MobilePattern))
            {
                return Json(new { success = false, msg = "手机号格式不正确，请重新填写" });
            }
            if (!long.TryParse(cookieId, out long recordId) || recordId <= 0)
            {
                return Json(new { success = false, msg = "请选择要使用的网盘Cookie" });
            }

            // 校验记录归属：网盘Cookie记录必须属于当前手机号（防止用别人的Cookie搭建站点）
            PanInviteExportEntity record = await new PanInviteExportService().GetEntity(recordId);
            if (record == null)
            {
                return Json(new { success = false, msg = "所选网盘Cookie记录不存在，请重新选择" });
            }
            if (!string.Equals((record.Mobile ?? "").Trim(), mobile, StringComparison.Ordinal))
            {
                return Json(new { success = false, msg = "所选网盘Cookie与当前手机号不匹配" });
            }

            if (siteName.Length == 0)
            {
                return Json(new { success = false, msg = "请填写站点名称" });
            }
            if (siteName.Length > 30)
            {
                return Json(new { success = false, msg = "站点名称不能超过 30 个字符" });
            }

            // 解密 Cookie（后续托管发布需要携带 Cookie 读取网盘资源；此处失败不落明文日志）
            string cookie;
            try
            {
                cookie = SecurityHelper.AESDecryptFromBase64(record.Cookie ?? string.Empty);
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                return Json(new { success = false, msg = "网盘Cookie解密失败，请重新上传网盘Cookie" });
            }
            if (string.IsNullOrWhiteSpace(cookie))
            {
                return Json(new { success = false, msg = "网盘Cookie为空，请重新上传网盘Cookie" });
            }

            StaticSiteBuildResult build;
            try
            {
                build = await StaticSiteBuildService.BuildAsync(mobile, siteName, recordId, cookie, NetHelper.Ip, theme, hideEmptyCategories);
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                return Json(new { success = false, msg = "搭建失败，请稍后重试" });
            }

            // 建站成功即视为「已导出静态站点」：置 IsExportSite=1 并回写导出时间（打标失败不影响主流程返回）
            if (build != null && build.Success)
            {
                try
                {
                    await new PanInviteExportBLL().MarkExportSite(recordId, DateTime.Now);
                }
                catch (Exception ex)
                {
                    LogHelper.Error(ex);
                }
            }

            return Json(new
            {
                success = build.Success,
                msg = build.Message,
                status = build.Status,
                url = build.SiteUrl ?? "",
                previewUrl = build.PreviewUrl ?? "",
                downloadUrl = build.DownloadUrl ?? "",
            });
        }

        /// <summary>
        /// 「一键搭建静态资源站点」面板的"查看预览"（POST /console/start/previewsite）。
        /// 校验顺序与"开始搭建"完全一致：验证码（一次性）→ 手机号格式 → 网盘Cookie记录（存在且归属当前手机号）
        /// → 站点名称 → 生成本地静态站点（不触发托管发布）→ 返回本站预览地址。
        /// 说明：本接口不读取网盘Cookie（仅做记录归属校验），任何失败分支都不回显 Cookie 内容。
        /// </summary>
        [HttpPost]
        [Route("console/start/previewsite")]
        public async Task<IActionResult> PreviewSite(string captcha, string mobile, string cookieId, string siteName, string theme, string showCat)
        {
            captcha = (captcha ?? "").Trim();
            mobile = (mobile ?? "").Trim();
            cookieId = (cookieId ?? "").Trim();
            siteName = (siteName ?? "").Trim();
            theme = NormalizeTheme(theme);
            bool hideEmptyCategories = string.Equals(showCat, "nonEmpty", StringComparison.OrdinalIgnoreCase);

            // 验证码一次性：无论校验是否通过都从 Session 移除，避免缓存图片 + 会话残留被复用
            SessionHelper session = new SessionHelper();
            string sessionCode = session.GetSession(StartSiteCaptchaSessionKey);
            session.RemoveSession(StartSiteCaptchaSessionKey);

            if (captcha.Length == 0)
            {
                return Json(new { success = false, msg = "请填写验证码" });
            }
            if (string.IsNullOrEmpty(sessionCode))
            {
                return Json(new { success = false, msg = "验证码已失效，请刷新验证码后重试" });
            }
            if (!string.Equals(captcha, sessionCode, StringComparison.OrdinalIgnoreCase))
            {
                return Json(new { success = false, msg = "验证码错误" });
            }

            if (mobile.Length == 0)
            {
                return Json(new { success = false, msg = "请填写手机号" });
            }
            if (!Regex.IsMatch(mobile, MobilePattern))
            {
                return Json(new { success = false, msg = "手机号格式不正确，请重新填写" });
            }
            if (!long.TryParse(cookieId, out long recordId) || recordId <= 0)
            {
                return Json(new { success = false, msg = "请选择要使用的网盘Cookie" });
            }

            // 校验记录归属：网盘Cookie记录必须属于当前手机号（防止预览他人站点）
            PanInviteExportEntity record = await new PanInviteExportService().GetEntity(recordId);
            if (record == null)
            {
                return Json(new { success = false, msg = "所选网盘Cookie记录不存在，请重新选择" });
            }
            if (!string.Equals((record.Mobile ?? "").Trim(), mobile, StringComparison.Ordinal))
            {
                return Json(new { success = false, msg = "所选网盘Cookie与当前手机号不匹配" });
            }

            if (siteName.Length == 0)
            {
                return Json(new { success = false, msg = "请填写站点名称" });
            }
            if (siteName.Length > 30)
            {
                return Json(new { success = false, msg = "站点名称不能超过 30 个字符" });
            }

            // 生成本地静态站点（数据源=pan_source_share 转存分享记录，与"开始搭建"一致）
            StaticSiteGenerator.GenerateResult gen;
            try
            {
                gen = await StaticSiteGenerator.GenerateAsync(mobile, recordId, siteName, theme, hideEmptyCategories);
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                return Json(new { success = false, msg = "预览生成失败，请稍后重试" });
            }
            if (gen == null || !gen.Success)
            {
                return Json(new { success = false, msg = string.IsNullOrWhiteSpace(gen?.Message) ? "预览生成失败，请稍后重试" : gen.Message });
            }

            string previewUrl = "/console/start/sitepreview?mobile=" + Uri.EscapeDataString(mobile) + "&recordId=" + recordId;
            return Json(new
            {
                success = true,
                msg = string.Format("预览站点已生成（共 {0} 个资源），正在打开预览…", gen.ItemCount),
                previewUrl = previewUrl,
            });
        }

        /// <summary>
        /// 静态站点归属校验（预览/导出共用）：
        /// 手机号格式 → 网盘Cookie记录存在 → 记录归属当前手机号 → 站点目录已生成。
        /// 返回 null 表示校验通过；否则返回中文错误信息。
        /// </summary>
        private async Task<string> ValidateSiteAccess(string mobile, long recordId)
        {
            if (mobile.Length == 0)
            {
                return "请先验证邀请是否成功";
            }
            if (!Regex.IsMatch(mobile, MobilePattern))
            {
                return "手机号格式不正确，请重新验证邀请";
            }
            if (recordId <= 0)
            {
                return "请选择要使用的网盘Cookie";
            }

            PanInviteExportEntity record = await new PanInviteExportService().GetEntity(recordId);
            if (record == null)
            {
                return "所选网盘Cookie记录不存在，请重新选择";
            }
            if (!string.Equals((record.Mobile ?? "").Trim(), mobile, StringComparison.Ordinal))
            {
                return "所选网盘Cookie与当前手机号不匹配";
            }

            string siteDir = StaticSiteGenerator.GetSiteDir(mobile, recordId);
            if (!Directory.Exists(siteDir))
            {
                return "站点尚未生成，请先点击「开始搭建」";
            }
            return null;
        }

        /// <summary>
        /// 静态资源站点预览（GET /console/start/sitepreview）。
        /// 归属校验后返回 category.html（单页分类 + 锚点）；
        /// 为避免相对样式路径在预览路由下失效，把 assets/site.css 内联进页面后整体输出。
        /// </summary>
        [HttpGet]
        [Route("console/start/sitepreview")]
        public async Task<IActionResult> SitePreview(string mobile, string recordId)
        {
            mobile = (mobile ?? "").Trim();
            recordId = (recordId ?? "").Trim();

            if (!long.TryParse(recordId, out long id) || id <= 0)
            {
                return Json(new { success = false, msg = "参数错误，请重新搭建站点" });
            }

            string err = await ValidateSiteAccess(mobile, id);
            if (err != null)
            {
                return Json(new { success = false, msg = err });
            }

            string siteDir = StaticSiteGenerator.GetSiteDir(mobile, id);
            string htmlPath = Path.Combine(siteDir, "category.html");
            if (!System.IO.File.Exists(htmlPath))
            {
                return Json(new { success = false, msg = "站点文件缺失，请重新搭建" });
            }

            try
            {
                string html = System.IO.File.ReadAllText(htmlPath, Encoding.UTF8);
                string cssPath = Path.Combine(siteDir, "assets", "site.css");
                if (System.IO.File.Exists(cssPath))
                {
                    string css = System.IO.File.ReadAllText(cssPath, Encoding.UTF8);
                    string linkTag = "<link rel=\"stylesheet\" href=\"assets/site.css\">";
                    if (html.Contains(linkTag, StringComparison.Ordinal))
                    {
                        html = html.Replace(linkTag, "<style>\n" + css + "\n</style>", StringComparison.Ordinal);
                    }
                }
                // 内联后无需再加载外部样式；直接以 HTML 输出，保证预览路由下样式完整
                return Content(html, "text/html; charset=utf-8");
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                return Json(new { success = false, msg = "预览失败，请稍后重试" });
            }
        }

        /// <summary>
        /// 静态资源站点整站导出（GET /console/start/siteexport）。
        /// 归属校验后把站点目录（index.html + category.html + assets/site.css）打包为 zip 下载，
        /// 可直接解压部署到任意静态托管。
        /// </summary>
        [HttpGet]
        [Route("console/start/siteexport")]
        public async Task<IActionResult> SiteExport(string mobile, string recordId)
        {
            mobile = (mobile ?? "").Trim();
            recordId = (recordId ?? "").Trim();

            if (!long.TryParse(recordId, out long id) || id <= 0)
            {
                return Json(new { success = false, msg = "参数错误，请重新搭建站点" });
            }

            string err = await ValidateSiteAccess(mobile, id);
            if (err != null)
            {
                return Json(new { success = false, msg = err });
            }

            string siteDir = StaticSiteGenerator.GetSiteDir(mobile, id);
            if (!System.IO.File.Exists(Path.Combine(siteDir, "category.html")))
            {
                return Json(new { success = false, msg = "站点文件缺失，请重新搭建" });
            }

            try
            {
                using (var ms = new MemoryStream())
                {
                    using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, true))
                    {
                        AddZipEntry(archive, siteDir, "index.html");
                        AddZipEntry(archive, siteDir, "category.html");
                        AddZipEntry(archive, Path.Combine(siteDir, "assets"), "site.css");
                    }
                    byte[] bytes = ms.ToArray();
                    string fileName = "site-" + id + ".zip";
                    return File(bytes, "application/zip", fileName);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                return Json(new { success = false, msg = "导出失败，请稍后重试" });
            }
        }

        /// <summary>把站点内的一个文件加入 zip 归档（entryName 为相对站点根目录的 / 分隔路径，如 "assets/site.css"）</summary>
        private static void AddZipEntry(ZipArchive archive, string baseDir, string entryName)
        {
            string filePath = Path.Combine(baseDir, entryName.Replace('/', Path.DirectorySeparatorChar));
            if (!System.IO.File.Exists(filePath))
            {
                return;
            }
            ZipArchiveEntry entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
            using (var input = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (Stream output = entry.Open())
            {
                input.CopyTo(output);
            }
        }

        /// <summary>
        /// 「一键转存并分享」面板的"开始转存"（POST /console/start/transfershare）。
        /// 校验顺序：验证码（一次性）→ 手机号/网盘Cookie记录 → 查询 pan_source 启用资源（Status=1 且未软删除）→
        /// 创建任务（同一手机号同一Cookie记录互斥）→ 后台线程逐条转存并分享。
        /// 数据源链接是 pan_source.Url（后台已完成转存的可用分享链接）；转存一个新分享写一条 pan_source_share。
        /// </summary>
        [HttpPost]
        [Route("console/start/transfershare")]
        public async Task<IActionResult> TransferShare(string captcha, string mobile, string cookieId)
        {
            captcha = (captcha ?? "").Trim();
            mobile = (mobile ?? "").Trim();
            cookieId = (cookieId ?? "").Trim();

            // 验证码一次性：无论校验是否通过都从 Session 移除，避免缓存图片 + 会话残留被复用
            SessionHelper session = new SessionHelper();
            string sessionCode = session.GetSession(StartTransferCaptchaSessionKey);
            session.RemoveSession(StartTransferCaptchaSessionKey);

            if (captcha.Length == 0)
            {
                return Json(new { success = false, msg = "请填写验证码" });
            }
            if (string.IsNullOrEmpty(sessionCode))
            {
                return Json(new { success = false, msg = "验证码已失效，请刷新验证码后重试" });
            }
            if (!string.Equals(captcha, sessionCode, StringComparison.OrdinalIgnoreCase))
            {
                return Json(new { success = false, msg = "验证码错误" });
            }

            if (mobile.Length == 0)
            {
                return Json(new { success = false, msg = "请先在「下级查询」页验证邀请成功" });
            }
            if (!Regex.IsMatch(mobile, MobilePattern))
            {
                return Json(new { success = false, msg = "手机号格式不正确，请重新验证邀请" });
            }
            if (!long.TryParse(cookieId, out long recordId) || recordId <= 0)
            {
                return Json(new { success = false, msg = "请选择要使用的网盘Cookie" });
            }

            // 校验记录归属：网盘Cookie记录必须属于当前手机号（防止用别人的Cookie转存）
            PanInviteExportEntity record = await new PanInviteExportService().GetEntity(recordId);
            if (record == null)
            {
                return Json(new { success = false, msg = "所选网盘Cookie记录不存在，请重新选择" });
            }
            if (!string.Equals((record.Mobile ?? "").Trim(), mobile, StringComparison.Ordinal))
            {
                return Json(new { success = false, msg = "所选网盘Cookie与当前手机号不匹配" });
            }

            // 数据源：pan_source 启用资源（Status=1 且 IsDelete!=1）
            List<PanSourceEntity> sources;
            try
            {
                sources = await new PanSourceService().GetEnabledList();
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                return Json(new { success = false, msg = "查询可转存资源失败，请稍后重试" });
            }

            // Roll 为前台转存数据源：Id 用 pan_source.Id，Title 用资源名称，SourceUrl 用 pan_source.Url
            List<QuarkPanTransferItem> items = sources
                .Where(s => s.Id.HasValue)
                .Select(s => new QuarkPanTransferItem
                {
                    Id = s.Id.Value,
                    Title = string.IsNullOrWhiteSpace(s.Title) ? string.Empty : s.Title,
                    SourceUrl = string.IsNullOrWhiteSpace(s.Url) ? string.Empty : s.Url,
                })
                .ToList();
            if (items.Count == 0)
            {
                return Json(new { success = false, msg = "站点暂无启用的转存资源" });
            }

            // 同一用户（手机号 + Cookie记录）同一时间只允许一个转存任务
            string userKey = mobile + "#" + recordId;
            string jobId = QuarkSourceShareTransferJobManager.Create(userKey, items, out CancellationToken token, out string error);
            if (jobId.Length == 0)
            {
                return Json(new { success = false, msg = error });
            }

            // 后台线程执行转存（不阻塞请求），前端通过 transfershareprogress 轮询进度
            QuarkSourceShareTransferRunner.Start(jobId, recordId, mobile, token);
            return Json(new { success = true, msg = "转存任务已启动", jobId = jobId, total = items.Count });
        }

        /// <summary>
        /// 「一键转存并分享」任务取消（POST /console/start/transfersharecancel）。
        /// 仅允许取消自己（手机号 + 网盘Cookie记录）正在运行的任务；取消后已完成的条目分享记录保留。
        /// 说明：单条转存约 1~5 秒，取消请求发出后当前正在处理的条目会跑完，再中断后续条目。
        /// </summary>
        [HttpPost]
        [Route("console/start/transfersharecancel")]
        public IActionResult TransferShareCancel(string jobId, string mobile, string cookieId)
        {
            jobId = (jobId ?? "").Trim();
            mobile = (mobile ?? "").Trim();
            cookieId = (cookieId ?? "").Trim();

            if (mobile.Length == 0)
            {
                return Json(new { success = false, msg = "请先在「下级查询」页验证邀请成功" });
            }
            if (!Regex.IsMatch(mobile, MobilePattern))
            {
                return Json(new { success = false, msg = "手机号格式不正确，请重新验证邀请" });
            }
            if (!long.TryParse(cookieId, out long recordId) || recordId <= 0)
            {
                return Json(new { success = false, msg = "请选择要使用的网盘Cookie" });
            }

            // 归属校验：只取消"该手机号 + 该Cookie记录"正在运行的任务，防越权取消他人任务
            string userKey = mobile + "#" + recordId;
            QuarkPanTransferState running = QuarkSourceShareTransferJobManager.GetLatestRunning(userKey);
            if (running == null || string.IsNullOrWhiteSpace(running.JobId))
            {
                return Json(new { success = false, msg = "没有正在运行的转存任务" });
            }
            if (!string.Equals(running.JobId, jobId, StringComparison.OrdinalIgnoreCase))
            {
                return Json(new { success = false, msg = "任务标识不匹配，请刷新页面后重试" });
            }

            if (!QuarkSourceShareTransferJobManager.Cancel(jobId))
            {
                return Json(new { success = false, msg = "取消失败：任务可能已结束，请刷新查看结果" });
            }
            return Json(new { success = true, msg = "已取消转存分享任务" });
        }

        /// <summary>
        /// 「一键转存并分享」残留任务清理（POST /console/start/transfersharecleanup）。
        /// 页面加载 / Cookie下拉框刷新后由前端静默调用：若该"手机号 + 网盘Cookie记录"仍有正在运行的任务
        /// （如刷新页面瞬间的自动取消请求未送达、浏览器异常退出的兜底场景），此处直接取消，
        /// 避免后台任务在页面无人值守时继续转存资源。归属校验与取消接口一致。
        /// </summary>
        [HttpPost]
        [Route("console/start/transfersharecleanup")]
        public IActionResult TransferShareCleanup(string mobile, string cookieId)
        {
            mobile = (mobile ?? "").Trim();
            cookieId = (cookieId ?? "").Trim();

            if (mobile.Length == 0)
            {
                return Json(new { success = false, msg = "请先在「下级查询」页验证邀请成功" });
            }
            if (!Regex.IsMatch(mobile, MobilePattern))
            {
                return Json(new { success = false, msg = "手机号格式不正确，请重新验证邀请" });
            }
            if (!long.TryParse(cookieId, out long recordId) || recordId <= 0)
            {
                return Json(new { success = false, msg = "请选择要使用的网盘Cookie" });
            }

            // 只清理"该手机号 + 该Cookie记录"正在运行的任务，防越权取消他人任务
            string userKey = mobile + "#" + recordId;
            QuarkPanTransferState running = QuarkSourceShareTransferJobManager.GetLatestRunning(userKey);
            if (running == null || string.IsNullOrWhiteSpace(running.JobId))
            {
                return Json(new { success = true, msg = "没有需要清理的转存任务" });
            }

            QuarkSourceShareTransferJobManager.Cancel(running.JobId);
            return Json(new { success = true, msg = "已取消残留的转存任务" });
        }

        /// <summary>
        /// 「一键转存并分享」转存预览（GET /console/start/transfersharepreview）。
        /// 点击"开始转存"前弹窗展示：本次将转存的资源总数，以及各资源分类的名称与数量。
        /// 数据源与"开始转存"完全一致（pan_source 中 Status=1 且未软删除的资源），
        /// 未绑定分类（SourceCategoryId 为空或 0）的资源归入「未分类」。
        /// 说明：仅做只读统计，不校验验证码、不消费验证码，避免弹窗确认阶段把一次性验证码用掉。
        /// </summary>
        [HttpGet]
        [Route("console/start/transfersharepreview")]
        public async Task<IActionResult> TransferSharePreview(string mobile, string cookieId)
        {
            mobile = (mobile ?? "").Trim();
            cookieId = (cookieId ?? "").Trim();

            // 与"开始转存"保持一致：先做基本归属校验，防越权 / 防无谓调用
            if (mobile.Length == 0)
            {
                return Json(new { success = false, msg = "请先在「下级查询」页验证邀请成功" });
            }
            if (!Regex.IsMatch(mobile, MobilePattern))
            {
                return Json(new { success = false, msg = "手机号格式不正确，请重新验证邀请" });
            }
            if (!long.TryParse(cookieId, out long recordId) || recordId <= 0)
            {
                return Json(new { success = false, msg = "请选择要使用的网盘Cookie" });
            }

            PanInviteExportEntity record = await new PanInviteExportService().GetEntity(recordId);
            if (record == null)
            {
                return Json(new { success = false, msg = "所选网盘Cookie记录不存在，请重新选择" });
            }
            if (!string.Equals((record.Mobile ?? "").Trim(), mobile, StringComparison.Ordinal))
            {
                return Json(new { success = false, msg = "所选网盘Cookie与当前手机号不匹配" });
            }

            // 数据源与"开始转存"一致：pan_source 启用资源（Status=1 且 IsDelete!=1）
            List<PanSourceEntity> sources;
            try
            {
                sources = await new PanSourceService().GetEnabledList();
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                return Json(new { success = false, msg = "查询可转存资源失败，请稍后重试" });
            }

            List<PanSourceEntity> items = (sources ?? new List<PanSourceEntity>())
                .Where(s => s.Id.HasValue)
                .ToList();
            if (items.Count == 0)
            {
                return Json(new { success = false, msg = "站点暂无启用的转存资源" });
            }

            // 分类ID → 分类名称 映射（与转存 Runner 的映射口径一致，读取失败按未分类处理）
            Dictionary<long, string> categoryNameMap = new Dictionary<long, string>();
            try
            {
                TData<List<PanSourceCategoryEntity>> categoryResult =
                    await new PanSourceCategoryBLL().GetList(new PanSourceCategoryListParam());
                if (categoryResult != null && categoryResult.Data != null)
                {
                    foreach (PanSourceCategoryEntity category in categoryResult.Data)
                    {
                        if (category == null || category.Id == null || category.Id.Value <= 0)
                        {
                            continue;
                        }
                        string name = (category.Name ?? string.Empty).Trim();
                        if (name.Length > 0 && !categoryNameMap.ContainsKey(category.Id.Value))
                        {
                            categoryNameMap[category.Id.Value] = name;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // 分类读取失败不影响统计，分类名缺失的资源归入「未分类」
                LogHelper.Error(ex);
            }

            // 按分类分组统计：未绑定（null/0）或名称缺失的资源归入「未分类」
            Dictionary<string, int> countByName = new Dictionary<string, int>();
            // 资源总大小：单位 M（FileSize 为 NULL 表示未分析，不计入总和）
            long totalSizeM = 0;
            string unclassifiedName = "未分类";
            foreach (PanSourceEntity item in items)
            {
                if (item.FileSize.HasValue && item.FileSize.Value > 0)
                {
                    totalSizeM += item.FileSize.Value;
                }
                string name = string.Empty;
                if (item.SourceCategoryId.HasValue && item.SourceCategoryId.Value > 0
                    && categoryNameMap.TryGetValue(item.SourceCategoryId.Value, out string resolved))
                {
                    name = resolved;
                }
                if (name.Length == 0)
                {
                    name = unclassifiedName;
                }
                if (!countByName.TryGetValue(name, out int count))
                {
                    countByName[name] = 0;
                }
                countByName[name] = count + 1;
            }

            // 按数量降序输出，「未分类」固定在最后（更贴近用户视角）
            List<object> categories = countByName
                .OrderBy(t => t.Key == unclassifiedName)
                .ThenByDescending(t => t.Value)
                .Select(t => (object)new { name = t.Key, count = t.Value })
                .ToList();

            return Json(new { success = true, msg = "获取成功", total = items.Count, totalSizeM = totalSizeM, categories = categories });
        }

        /// <summary>
        /// 「一键转存并分享」任务的进度查询（GET /console/start/transfershareprogress?jobId=xxx）。
        /// 返回任务整体状态与逐条结果，供前端轮询展示。
        /// </summary>
        [HttpGet]
        [Route("console/start/transfershareprogress")]
        public IActionResult TransferShareProgress(string jobId)
        {
            jobId = (jobId ?? "").Trim();
            if (jobId.Length == 0)
            {
                return Json(new { success = false, msg = "缺少任务标识" });
            }
            QuarkPanTransferState state = QuarkSourceShareTransferJobManager.Get(jobId);
            if (state == null)
            {
                return Json(new { success = false, msg = "任务不存在或已超时清理" });
            }
            return Json(new { success = true, data = state });
        }
    }
}
