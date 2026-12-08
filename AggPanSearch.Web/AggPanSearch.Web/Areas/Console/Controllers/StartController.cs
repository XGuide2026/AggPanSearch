using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using AggPanSearch.Business.PanManage;
using AggPanSearch.Business.PanManage.Quark;
using AggPanSearch.Entity.PanManage;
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

        /// <summary>名称最大长度（与 pan_inviteexport.Name 列长度一致，前端 maxlength=20）</summary>
        private const int MaxNameLength = 20;

        /// <summary>手机号正则：1 开头、第二位 3-9、共 11 位（与"下级查询"页前后端校验规则一致）</summary>
        private const string MobilePattern = @"^1[3-9]\d{9}$";

        /// <summary>Cookie 最大长度（网盘 Cookie 一般在 1~4KB 之间，留足冗余）</summary>
        private const int MaxCookieLength = 8192;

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
