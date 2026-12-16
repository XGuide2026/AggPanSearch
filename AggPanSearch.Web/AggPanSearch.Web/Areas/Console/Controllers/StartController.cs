using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using AggPanSearch.Business.PanManage;
using AggPanSearch.Business.PanManage.Quark;
using AggPanSearch.Entity.PanManage;
using AggPanSearch.PanTool.Quark;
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

        /// <summary>"一键导出资源表格"面板验证码 Session 键，与其他面板验证码隔离（互相不顶掉）</summary>
        private const string StartTableCaptchaSessionKey = "StartTableCaptchaCode";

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
        /// 弹窗承载页：上传网盘Cookie（GET /console/start/step-cookie）。
        /// 由 start 页"去上传"按钮以 iframe 弹窗方式打开，独立无布局页面，屏蔽 SEO。
        /// </summary>
        [HttpGet]
        [Route("console/start/step-cookie")]
        public IActionResult StepCookie()
        {
            ViewData["RobotsMeta"] = "noindex, nofollow";
            ViewData["CanonicalPath"] = null;
            // 注入站点配置：承载页为 Layout=null 的独立 iframe 页，_ThemeVars 局部视图需读取当前主题
            ViewData["Config"] = Config;
            return View();
        }

        /// <summary>
        /// 弹窗承载页：一键批量转存并分享本站"资源分类"（GET /console/start/step-transfer）。
        /// 由 start 页"去使用"按钮以 iframe 弹窗方式打开，独立无布局页面，屏蔽 SEO。
        /// </summary>
        [HttpGet]
        [Route("console/start/step-transfer")]
        public IActionResult StepTransfer()
        {
            ViewData["RobotsMeta"] = "noindex, nofollow";
            ViewData["CanonicalPath"] = null;
            // 注入站点配置：承载页为 Layout=null 的独立 iframe 页，_ThemeVars 局部视图需读取当前主题
            ViewData["Config"] = Config;
            return View();
        }

        /// <summary>
        /// 弹窗承载页：一键搭建静态资源站点（GET /console/start/step-site）。
        /// 由 start 页"去使用"按钮以 iframe 弹窗方式打开，独立无布局页面，屏蔽 SEO。
        /// </summary>
        [HttpGet]
        [Route("console/start/step-site")]
        public IActionResult StepSite()
        {
            ViewData["RobotsMeta"] = "noindex, nofollow";
            ViewData["CanonicalPath"] = null;
            // 注入站点配置：承载页为 Layout=null 的独立 iframe 页，_ThemeVars 局部视图需读取当前主题
            ViewData["Config"] = Config;
            return View();
        }

        /// <summary>
        /// 弹窗承载页：一键导出资源表格（GET /console/start/step-table）。
        /// 由 start 页"去使用"按钮以 iframe 弹窗方式打开，独立无布局页面，屏蔽 SEO。
        /// </summary>
        [HttpGet]
        [Route("console/start/step-table")]
        public IActionResult StepTable()
        {
            ViewData["RobotsMeta"] = "noindex, nofollow";
            ViewData["CanonicalPath"] = null;
            // 注入站点配置：承载页为 Layout=null 的独立 iframe 页，_ThemeVars 局部视图需读取当前主题
            ViewData["Config"] = Config;
            return View();
        }

        /// <summary>
        /// 弹窗承载页：加入转存互助群（三步完成冷启动）（GET /console/start/step-group）。
        /// 由 start 页"加入"按钮以 iframe 弹窗方式打开，独立无布局页面，屏蔽 SEO。
        /// </summary>
        [HttpGet]
        [Route("console/start/step-group")]
        public IActionResult StepGroup()
        {
            ViewData["RobotsMeta"] = "noindex, nofollow";
            ViewData["CanonicalPath"] = null;
            // 注入站点配置：承载页为 Layout=null 的独立 iframe 页，_ThemeVars 局部视图需读取当前主题
            ViewData["Config"] = Config;
            return View();
        }

        /// <summary>
        /// 静态站点示例（GET /console/start/site-example）：
        /// 用本站 pan_source 启用资源 + 资源分类，内存生成一个"静态站点"长什么样的预览页面，
        /// 供 start 页「静态站点示例」链接打开。HTML 内已注入 robots noindex，不被搜索引擎抓取。
        /// </summary>
        [HttpGet]
        [Route("console/start/site-example")]
        public async Task<IActionResult> SiteExample()
        {
            string html = await StaticSiteGenerator.GenerateExampleHtmlAsync(null);
            if (string.IsNullOrWhiteSpace(html))
            {
                html = "<!DOCTYPE html><html lang=\"zh-CN\"><head><meta charset=\"utf-8\">"
                     + "<meta name=\"robots\" content=\"noindex, nofollow\"><title>52盘搜</title></head>"
                     + "<body style=\"font-family:system-ui,sans-serif;padding:60px 20px;text-align:center;color:#555\">"
                     + "<h2>52盘搜</h2><p>暂无资源，去后台添加资源后再来查看示例</p></body></html>";
            }
            return Content(html, "text/html; charset=utf-8");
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
        /// "一键导出资源表格"面板验证码图片接口（GET /console/start/tablecaptcha）。
        /// 独立 Session 键，与上传面板、搭建站点面板、转存面板的验证码互不影响。
        /// </summary>
        [HttpGet]
        [Route("console/start/tablecaptcha")]
        [SupportedOSPlatform("windows")]
        public IActionResult TableCaptcha()
        {
            Tuple<string, int> captchaCode = CaptchaHelper.GetCaptchaCode();
            byte[] bytes = CaptchaHelper.CreateCaptchaImage(captchaCode.Item1);
            new SessionHelper().WriteSession(StartTableCaptchaSessionKey, captchaCode.Item2);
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
        /// 归属校验后返回 index.html（单页分类 + 锚点）；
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
            string htmlPath = Path.Combine(siteDir, "index.html");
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
        /// 归属校验后把站点目录（index.html + assets/site.css）打包为 zip 下载，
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
            if (!System.IO.File.Exists(Path.Combine(siteDir, "index.html")))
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
                        AddZipEntry(archive, siteDir, "assets/site.css");
                    }
                    byte[] bytes = ms.ToArray();
                    // 下载文件名与前端「点击下载 {站点名称}.zip」一致；提取失败回退 site-{id}.zip
                    string siteName = ReadSiteName(siteDir);
                    string fileName = (siteName.Length > 0 ? SanitizeFileName(siteName) : "site-" + id) + ".zip";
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

        /// <summary>从站点 index.html 的 &lt;title&gt; 提取站点名称（形如 "站点名 - 网盘资源站"，取前缀），失败返回空串</summary>
        private static string ReadSiteName(string siteDir)
        {
            try
            {
                string html = System.IO.File.ReadAllText(Path.Combine(siteDir, "index.html"), Encoding.UTF8);
                const string openTag = "<title>";
                int s = html.IndexOf(openTag, StringComparison.OrdinalIgnoreCase);
                int e = s < 0 ? -1 : html.IndexOf("</title>", s, StringComparison.OrdinalIgnoreCase);
                if (s < 0 || e <= s) return string.Empty;
                string title = html.Substring(s + openTag.Length, e - s - openTag.Length);
                const string suffix = " - 网盘资源站";
                if (title.EndsWith(suffix, StringComparison.Ordinal)) title = title.Substring(0, title.Length - suffix.Length);
                return WebUtility.HtmlDecode(title).Trim();
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                return string.Empty;
            }
        }

        /// <summary>过滤 Windows 非法文件名字符，其余字符保留（含中文），空结果回退 "site"</summary>
        private static string SanitizeFileName(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder(name.Length);
            foreach (char c in name)
            {
                if (Array.IndexOf(invalid, c) >= 0) sb.Append('_');
                else sb.Append(c);
            }
            string r = sb.ToString().Trim().Trim('.');
            return r.Length > 0 ? r : "site";
        }

        /// <summary>
        /// 「一键转存并分享」面板的"开始转存"（POST /console/start/transfershare）。
        /// 校验顺序：验证码（一次性）→ 手机号/网盘Cookie记录 → 查询 pan_source 启用资源（Status=1 且未软删除）→
        /// 创建任务（同一手机号同一Cookie记录互斥）→ 后台线程逐条转存并分享。
        /// 数据源链接是 pan_source.Url（后台已完成转存的可用分享链接）；转存一个新分享写一条 pan_source_share。
        /// ids 为「选择资源」弹窗勾选的资源ID（逗号分隔）：非空时只转存所选资源，为空/未传时保持原有全量行为。
        /// </summary>
        [HttpPost]
        [Route("console/start/transfershare")]
        public async Task<IActionResult> TransferShare(string captcha, string mobile, string cookieId, string ids)
        {
            captcha = (captcha ?? "").Trim();
            mobile = (mobile ?? "").Trim();
            cookieId = (cookieId ?? "").Trim();
            ids = (ids ?? "").Trim();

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

            // 归属校验：手机号格式 + 网盘Cookie记录必须属于当前手机号（防止用别人的Cookie转存）
            (string ownerError, long recordId) = await ValidateTransferOwner(mobile, cookieId);
            if (ownerError != null)
            {
                return Json(new { success = false, msg = ownerError });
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

            // 只转存「选择资源」弹窗勾选的资源：ids 为空时保持原有全量行为（兼容旧调用）
            HashSet<long> selectedIds = ParseResourceIds(ids);

            // Roll 为前台转存数据源：Id 用 pan_source.Id，Title 用资源名称，SourceUrl 用 pan_source.Url
            List<QuarkPanTransferItem> items = sources
                .Where(s => s.Id.HasValue)
                .Where(s => selectedIds.Count == 0 || selectedIds.Contains(s.Id.Value))
                .Select(s => new QuarkPanTransferItem
                {
                    Id = s.Id.Value,
                    Title = string.IsNullOrWhiteSpace(s.Title) ? string.Empty : s.Title,
                    SourceUrl = string.IsNullOrWhiteSpace(s.Url) ? string.Empty : s.Url,
                })
                .ToList();
            if (items.Count == 0)
            {
                // 指定了所选资源却一条都没匹配上：说明资源已被删除/禁用，提示重新选择
                string emptyMsg = selectedIds.Count > 0 ? "所选资源已失效，请重新选择资源" : "站点暂无启用的转存资源";
                return Json(new { success = false, msg = emptyMsg });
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
        /// 点击"开始转存"前弹窗展示：本次将转存的资源总数，以及各资源分类的名称、数量与总大小。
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
            var (ownerError, _) = await ValidateTransferOwner(mobile, cookieId);
            if (ownerError != null)
            {
                return Json(new { success = false, msg = ownerError });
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
            // 各分类资源总大小：单位 M（FileSize 为 NULL 表示未分析，不计入总和），口径与顶部 totalSizeM 一致
            Dictionary<string, long> sizeByName = new Dictionary<string, long>();
            // 资源总大小：单位 M（FileSize 为 NULL 表示未分析，不计入总和）
            long totalSizeM = 0;
            string unclassifiedName = "未分类";
            foreach (PanSourceEntity item in items)
            {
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
                if (item.FileSize.HasValue && item.FileSize.Value > 0)
                {
                    totalSizeM += item.FileSize.Value;
                    if (!sizeByName.TryGetValue(name, out long categorySize))
                    {
                        sizeByName[name] = 0;
                    }
                    sizeByName[name] = categorySize + item.FileSize.Value;
                }
            }

            // 按数量降序输出，「未分类」固定在最后（更贴近用户视角）
            List<object> categories = countByName
                .OrderBy(t => t.Key == unclassifiedName)
                .ThenByDescending(t => t.Value)
                .Select(t => (object)new { name = t.Key, count = t.Value, sizeM = sizeByName.TryGetValue(t.Key, out long categorySize) ? categorySize : 0L })
                .ToList();

            return Json(new { success = true, msg = "获取成功", total = items.Count, totalSizeM = totalSizeM, categories = categories });
        }

        /// <summary>
        /// 「一键转存并分享」选择资源弹窗的资源清单（GET /console/start/transfersharesource）。
        /// 归属校验后一次性返回：资源分类（分类ID、名称、数量、合计大小）与全量资源清单（ID、名称、大小、分类ID），
        /// 供弹窗左侧分类多选与右侧资源表格渲染，不分页。数据源与"开始转存"一致（pan_source 启用资源）。
        /// 说明：仅只读查询，不校验/不消费验证码；资源ID与分类ID统一序列化为字符串，避免前端 long 精度丢失。
        /// </summary>
        [HttpGet]
        [Route("console/start/transfersharesource")]
        public async Task<IActionResult> TransferShareResource(string mobile, string cookieId)
        {
            mobile = (mobile ?? "").Trim();
            cookieId = (cookieId ?? "").Trim();

            var (ownerError, _) = await ValidateTransferOwner(mobile, cookieId);
            if (ownerError != null)
            {
                return Json(new { success = false, msg = ownerError });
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

            // 分类ID → 分类名称 映射（与转存 Runner / 预览接口口径一致，读取失败按未分类处理）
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
                        // 「全部资源」是前台导航用的聚合分类，不作为资源分类出现在选择弹窗中：
                        // 不写入名称映射，使其下资源自动归入「未分类」（categoryId = 0），资源仍可被勾选转存
                        if (name.Length > 0 && name != "全部资源" && !categoryNameMap.ContainsKey(category.Id.Value))
                        {
                            categoryNameMap[category.Id.Value] = name;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // 分类读取失败不影响清单，分类名缺失的资源归入「未分类」
                LogHelper.Error(ex);
            }

            const string unclassifiedName = "未分类";
            // 分类聚合：分类ID（0 = 未分类）→ 数量 / 合计大小（FileSize 单位 M，NULL 表示未分析不计入）
            Dictionary<long, int> catCount = new Dictionary<long, int>();
            Dictionary<long, long> catSize = new Dictionary<long, long>();
            Dictionary<long, string> catName = new Dictionary<long, string>();
            List<object> resourceList = new List<object>(items.Count);
            long totalSizeM = 0;
            foreach (PanSourceEntity item in items)
            {
                // 未绑定分类（null/0）或分类名缺失 → 归入「未分类」，分类ID 固定 0
                long categoryId = 0;
                string categoryName = unclassifiedName;
                if (item.SourceCategoryId.HasValue && item.SourceCategoryId.Value > 0
                    && categoryNameMap.TryGetValue(item.SourceCategoryId.Value, out string resolved))
                {
                    categoryId = item.SourceCategoryId.Value;
                    categoryName = resolved;
                }

                int? sizeM = (item.FileSize.HasValue && item.FileSize.Value > 0) ? item.FileSize.Value : (int?)null;
                totalSizeM += sizeM.HasValue ? sizeM.Value : 0;

                if (!catCount.ContainsKey(categoryId))
                {
                    catCount[categoryId] = 0;
                    catSize[categoryId] = 0;
                    catName[categoryId] = categoryName;
                }
                catCount[categoryId] = catCount[categoryId] + 1;
                catSize[categoryId] = catSize[categoryId] + (sizeM.HasValue ? sizeM.Value : 0);

                resourceList.Add(new
                {
                    id = item.Id.Value.ToString(),
                    title = string.IsNullOrWhiteSpace(item.Title) ? string.Empty : item.Title,
                    // 资源链接：供弹窗「资源名称」渲染为可点击的 a 标签（前端仅放行 http/https）
                    url = (item.Url ?? string.Empty).Trim(),
                    sizeM = sizeM,
                    categoryId = categoryId.ToString(),
                });
            }

            // 分类排序与预览接口一致：按数量降序，「未分类」固定最后
            List<object> categories = catCount.Keys
                .OrderBy(id => id == 0)
                .ThenByDescending(id => catCount[id])
                .Select(id => (object)new
                {
                    id = id.ToString(),
                    name = catName[id],
                    count = catCount[id],
                    sizeM = catSize[id],
                })
                .ToList();

            return Json(new
            {
                success = true,
                msg = "获取成功",
                total = items.Count,
                totalSizeM = totalSizeM,
                categories = categories,
                items = resourceList,
            });
        }

        /// <summary>
        /// 「一键转存并分享」相关接口的公共归属校验：手机号非空 → 手机号格式 → 网盘Cookie记录ID → 记录存在 → 记录归属匹配。
        /// 校验通过返回 error=null（recordId 为有效记录ID）；失败返回可直接返回给前端的错误文案（recordId=0）。
        /// </summary>
        private async Task<(string error, long recordId)> ValidateTransferOwner(string mobile, string cookieId)
        {
            if (mobile.Length == 0)
            {
                return ("请先在「下级查询」页验证邀请成功", 0);
            }
            if (!Regex.IsMatch(mobile, MobilePattern))
            {
                return ("手机号格式不正确，请重新验证邀请", 0);
            }
            if (!long.TryParse(cookieId, out long recordId) || recordId <= 0)
            {
                return ("请选择要使用的网盘Cookie", 0);
            }

            PanInviteExportEntity record = await new PanInviteExportService().GetEntity(recordId);
            if (record == null)
            {
                return ("所选网盘Cookie记录不存在，请重新选择", 0);
            }
            if (!string.Equals((record.Mobile ?? "").Trim(), mobile, StringComparison.Ordinal))
            {
                return ("所选网盘Cookie与当前手机号不匹配", 0);
            }
            return (null, recordId);
        }

        /// <summary>
        /// 解析逗号分隔的资源ID串：忽略空项、非法值与非正数，返回去重集合。
        /// 返回空集合表示"未指定资源"（调用方按全量处理，兼容旧行为）。
        /// </summary>
        private static HashSet<long> ParseResourceIds(string ids)
        {
            HashSet<long> result = new HashSet<long>();
            if (string.IsNullOrWhiteSpace(ids))
            {
                return result;
            }
            string[] parts = ids.Split(',');
            foreach (string part in parts)
            {
                if (long.TryParse((part ?? "").Trim(), out long id) && id > 0)
                {
                    result.Add(id);
                }
            }
            return result;
        }

        /// <summary>
        /// 「一键导出资源文件」导出（POST /console/start/tableexport）。
        /// 归属校验（手机号 + 网盘Cookie记录）后，读取该手机号在该Cookie记录下已转存分享的资源（pan_source_share），
        /// 按 format 生成下载：
        /// - xlsx：每个资源分类一个工作表（Sheet）的工作簿；
        /// - md：一个总 md（所有分类资源汇总）+ 每个有资源的分类一个 md 文件，以及与之对应的「HTML格式(可支持上传到飞书)」html 文件，
        ///   Markdown 与 HTML 分别放到压缩包内的两个文件夹中（无资源的分类不生成文件）。
        /// columns 为勾选的数据列（逗号分隔的列标识，title/url 为必选列永远输出），
        /// 未传或非法时回退默认两列。失败返回 JSON {success,msg}，不泄露 Cookie/内部细节。
        /// </summary>
        [HttpPost]
        [Route("console/start/tableexport")]
        public async Task<IActionResult> ExportTable(string captcha, string mobile, string cookieId, string name, string columns, string format)
        {
            captcha = (captcha ?? "").Trim();
            mobile = (mobile ?? "").Trim();
            cookieId = (cookieId ?? "").Trim();
            name = (name ?? "").Trim();
            columns = (columns ?? "").Trim();
            format = (format ?? "").Trim().ToLowerInvariant();
            if (format != "xlsx" && format != "md") format = "xlsx";

            // 验证码一次性：无论校验是否通过都从 Session 移除，避免缓存图片 + 会话残留被复用
            SessionHelper session = new SessionHelper();
            string sessionCode = session.GetSession(StartTableCaptchaSessionKey);
            session.RemoveSession(StartTableCaptchaSessionKey);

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
                return Json(new { success = false, msg = "请先验证邀请是否成功" });
            }
            if (!Regex.IsMatch(mobile, MobilePattern))
            {
                return Json(new { success = false, msg = "手机号格式不正确，请重新验证邀请" });
            }
            if (!long.TryParse(cookieId, out long recordId) || recordId <= 0)
            {
                return Json(new { success = false, msg = "请选择要使用的网盘Cookie" });
            }

            // 校验记录归属：网盘Cookie记录必须属于当前手机号（防止导出他人Cookie的资源）
            PanInviteExportEntity record = await new PanInviteExportService().GetEntity(recordId);
            if (record == null)
            {
                return Json(new { success = false, msg = "所选网盘Cookie记录不存在，请重新选择" });
            }
            if (!string.Equals((record.Mobile ?? "").Trim(), mobile, StringComparison.Ordinal))
            {
                return Json(new { success = false, msg = "所选网盘Cookie与当前手机号不匹配" });
            }

            // 数据源：该手机号 + 该Cookie记录下已转存分享的资源（与静态资源站点/预览同源）
            List<PanSourceShareEntity> shares;
            try
            {
                shares = await new PanSourceShareService().FindListByMobileAndExport(mobile, recordId);
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                return Json(new { success = false, msg = "查询转存分享资源失败，请稍后重试" });
            }
            shares = shares ?? new List<PanSourceShareEntity>();
            if (shares.Count == 0)
            {
                return Json(new { success = false, msg = "该手机号在该网盘Cookie下暂无已转存分享的资源，请先使用「一键转存并分享」" });
            }

            // 分类名称映射（读取失败不影响导出，分类名缺失的资源归入「未分类」）
            var categoryNameMap = new Dictionary<long, string>();
            try
            {
                var catObj = await new PanSourceCategoryBLL().GetList(new PanSourceCategoryListParam());
                if (catObj != null && catObj.Data != null)
                {
                    foreach (var c in catObj.Data)
                    {
                        if (c == null || c.Id == null || c.Id.Value <= 0) continue;
                        string catName = (c.Name ?? string.Empty).Trim();
                        if (catName.Length > 0 && !categoryNameMap.ContainsKey(c.Id.Value))
                        {
                            categoryNameMap[c.Id.Value] = catName;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
            }

            // 网站网址（pan_conf.web_address）：把资源图片的相对路径拼成完整地址；未配置时保留原路径，不影响导出
            string webAddress = string.Empty;
            try
            {
                var confList = await new PanConfService().GetList(new PanConfListParam { ConfKey = "web_address" });
                var confRow = confList?.FirstOrDefault(t => string.Equals(t.ConfKey?.Trim(), "web_address", StringComparison.OrdinalIgnoreCase));
                webAddress = confRow?.ConfValue?.Trim() ?? string.Empty;
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
            }

            // 按分类分组：未绑定分类（null/0/名称缺失）归入「未分类」，固定在最后
            const string unclassified = "未分类";
            var sheetsByName = new Dictionary<string, ResourceTableExcelBuilder.Sheet>(StringComparer.Ordinal);
            var sheetOrder = new List<string>();
            foreach (var item in shares.OrderByDescending(t => t.BaseCreateTime ?? DateTime.MinValue))
            {
                string catName = string.Empty;
                if (item.SourceCategoryId.HasValue && item.SourceCategoryId.Value > 0
                    && categoryNameMap.TryGetValue(item.SourceCategoryId.Value, out string resolved))
                {
                    catName = resolved;
                }
                if (catName.Length == 0)
                {
                    catName = unclassified;
                }
                if (!sheetsByName.TryGetValue(catName, out ResourceTableExcelBuilder.Sheet sheet))
                {
                    sheet = new ResourceTableExcelBuilder.Sheet { Name = catName };
                    sheetsByName[catName] = sheet;
                    sheetOrder.Add(catName);
                }
                sheet.Rows.Add(MapTableRow(item, webAddress));
            }
            var sheets = sheetOrder
                .OrderBy(t => t == unclassified ? 1 : 0)
                .ThenBy(t => t, StringComparer.Ordinal)
                .Select(t => sheetsByName[t])
                .ToList();

            // 数据列：勾选列（按前端顺序），解析失败时回退默认两列
            List<string> columnKeys = ParseTableColumns(columns);

            // 下载文件名：优先表格名称，未填写回退"分类资源"
            string tableName = name.Length > 0 ? name : "分类资源";

            if (format == "md")
            {
                byte[] mdZipBytes;
                try
                {
                    mdZipBytes = BuildMarkdownZip(sheets, columnKeys);
                }
                catch (Exception ex)
                {
                    LogHelper.Error(ex);
                    return Json(new { success = false, msg = "Markdown 文件生成失败，请稍后重试" });
                }
                if (mdZipBytes == null || mdZipBytes.Length == 0)
                {
                    return Json(new { success = false, msg = "Markdown 文件生成失败，请稍后重试" });
                }
                // 导出成功即视为「已导出资源表格」：置 IsExportTable=1 并回写导出时间（打标失败不影响下载返回）
                await MarkExportTableSafely(recordId);
                // zip 包：总 md + 各分类 md，下载名为"表格名称.zip"
                return File(mdZipBytes, "application/zip", SanitizeFileName(tableName) + ".zip");
            }

            byte[] bytes;
            try
            {
                bytes = ResourceTableExcelBuilder.BuildXlsx(sheets, columnKeys);
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                return Json(new { success = false, msg = "表格生成失败，请稍后重试" });
            }
            if (bytes == null || bytes.Length == 0)
            {
                return Json(new { success = false, msg = "表格生成失败，请稍后重试" });
            }

            // 导出成功即视为「已导出资源表格」：置 IsExportTable=1 并回写导出时间（打标失败不影响下载返回）
            await MarkExportTableSafely(recordId);

            string fileName = SanitizeFileName(tableName) + ".xlsx";
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }

        /// <summary>
        /// 生成 Markdown 导出 zip 包（含「Markdown格式/」与「HTML格式(可支持上传到飞书)/」两个文件夹）：
        /// 复用 ResourceTableExportHelper 的统一打包逻辑（前台/后台导出口径一致）。
        /// </summary>
        private static byte[] BuildMarkdownZip(List<ResourceTableExcelBuilder.Sheet> sheets, List<string> columnKeys)
        {
            return ResourceTableExportHelper.BuildMarkdownZip(sheets, columnKeys);
        }

        /// <summary>
        /// 导出资源表格成功后的落库标记：置 IsExportTable=1 并回写导出时间 ExportTableTime。
        /// 与静态站点打标（MarkExportSite）一致，标记失败仅记录日志，不影响文件下载返回。
        /// </summary>
        private async Task MarkExportTableSafely(long recordId)
        {
            try
            {
                await new PanInviteExportBLL().MarkExportTable(recordId, DateTime.Now);
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
            }
        }

        /// <summary>
        /// 解析导出数据列：仅接受合法列标识（title/url/size/image/intro），按传入顺序去重；
        /// 资源名称（title）、分享链接（url）为必选列，缺失时强制补在最前（防止参数被篡改后绕过必选约束）。
        /// </summary>
        private static List<string> ParseTableColumns(string columns)
        {
            var valid = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "title", "url", "size", "image", "intro" };
            var result = new List<string>();
            if (!string.IsNullOrWhiteSpace(columns))
            {
                foreach (string part in columns.Split(','))
                {
                    string key = (part ?? string.Empty).Trim().ToLowerInvariant();
                    if (valid.Contains(key) && !result.Contains(key))
                    {
                        result.Add(key);
                    }
                }
            }

            // 必选列兜底：title、url 恒在输出列中，且固定在列首
            var required = new[] { "title", "url" };
            var optional = result.Where(k => k != "title" && k != "url").ToList();
            result.Clear();
            result.AddRange(required);
            result.AddRange(optional);
            return result;
        }

        /// <summary>把分享记录映射为导出表格的一行</summary>
        private static ResourceTableExcelBuilder.Row MapTableRow(PanSourceShareEntity item, string webAddress)
        {
            return new ResourceTableExcelBuilder.Row
            {
                Title = (item.Title ?? string.Empty).Trim(),
                PanType = PanTypeName(item.IsType),
                Url = (item.Url ?? string.Empty).Trim(),
                Code = (item.Code ?? string.Empty).Trim(),
                FileSize = FormatTableSize(item.FileSize),
                FileCount = item.FileCount.HasValue && item.FileCount.Value > 0 ? item.FileCount.Value.ToString() : string.Empty,
                Validity = (item.ShareValidityPeriod ?? string.Empty).Trim(),
                Image = FirstTableImage(item.VodPic, webAddress),
                Intro = CleanTableIntro(item.VodContent),
            };
        }

        /// <summary>网盘类型名称（与静态站点生成器 PanNames 口径一致）</summary>
        private static string PanTypeName(int? isType)
        {
            int i = isType ?? -1;
            return i >= 0 && i < TablePanNames.Length ? TablePanNames[i] : "网盘";
        }

        private static readonly string[] TablePanNames = "夸克,阿里云,百度,UC,迅雷,123云盘,115,天翼,移动,磁力,光鸭".Split(',');

        /// <summary>文件大小：单位 M（NULL/0 显示未知），>=1024 显示 G</summary>
        private static string FormatTableSize(int? size)
        {
            if (!size.HasValue || size.Value <= 0) return "未知";
            return size.Value >= 1024 ? (size.Value / 1024.0).ToString("0.##") + "G" : size.Value + "M";
        }

        /// <summary>资源图片：取第一张，相对路径补前导斜杠，再按网站网址拼成完整地址</summary>
        private static string FirstTableImage(string raw, string webAddress)
        {
            string r = (raw ?? string.Empty).Trim();
            if (r.Length == 0) return string.Empty;
            string first = r.Split(new[] { ';', ',', '|' }, StringSplitOptions.RemoveEmptyEntries)
                           .Select(p => p.Trim()).FirstOrDefault() ?? string.Empty;
            if (first.Length == 0) return string.Empty;
            if (first.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                || first.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                return first;
            }
            if (!first.StartsWith("/"))
            {
                first = "/" + first;
            }
            string baseUrl = (webAddress ?? string.Empty).Trim().TrimEnd('/');
            if (baseUrl.Length == 0) return first;
            if (!baseUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                && !baseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                baseUrl = "https://" + baseUrl;
            }
            return baseUrl + first;
        }

        /// <summary>资源介绍：换行转空格，超长截断（Excel 单元格内展示用）</summary>
        private static string CleanTableIntro(string value)
        {
            string s = (value ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
            if (s.Length > 300) s = s.Substring(0, 300) + "…";
            return s;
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
