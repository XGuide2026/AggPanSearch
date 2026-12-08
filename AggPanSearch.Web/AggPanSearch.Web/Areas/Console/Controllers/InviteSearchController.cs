using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using AggPanSearch.Business.PanManage;
using AggPanSearch.Util;
using AggPanSearch.Web.Areas.UserFrontend.Models;
using AggPanSearch.Web.Areas.UserFrontend.Services;

namespace AggPanSearch.Web.Areas.Console.Controllers
{
    /// <summary>
    /// 描 述：前台"查询下级"页面。
    /// 输入手机号调 tg.bd.cn 团队名单接口（Playwright，Cookie/Token 由 appsettings 注入），
    /// 每次查询落一条 pan_invitesearch 记录；页面屏蔽 SEO（noindex，无任何对外入口链接）。
    /// </summary>
    [Area("Console")]
    public class InviteSearchController : Controller
    {
        /// <summary>手机号正则以 1 开头，第二位 3-9，共 11 位（前端 / 后端校验规则一致）</summary>
        private const string MobilePattern = @"^1[3-9]\d{9}$";

        /// <summary>验证码 Session 键，与后台登录 CaptchaCode / 版权投诉 ComplaintCaptchaCode 隔离</summary>
        private const string InviteCaptchaSessionKey = "InviteCaptchaCode";

        private readonly IUserFrontendService _service;

        public InviteSearchController(IUserFrontendService service)
        {
            _service = service;
        }

        private SiteConfig Config => _service.GetConfig();

        /// <summary>查询下级页面（无导航/页脚入口，未在任何页面引用；短路由 /console/invite，长路由兼容保留）。</summary>
        [HttpGet]
        [Route("console/invite")]
        [Route("Console/InviteSearch/Index")]
        public IActionResult Index()
        {
            SiteConfig config = Config;
            ViewData["Config"] = config;
            ViewData["IsHome"] = false;
            ViewData["Keyword"] = "";
            ViewData["Title"] = "查询下级 - " + config.AppName;
            ViewData["SeoTitle"] = "查询下级 - " + config.AppName;
            // 屏蔽 SEO：robots 禁止收录；不设置 CanonicalPath / OgImage，避免生成指向本页的规范链接与分享图
            ViewData["RobotsMeta"] = "noindex, nofollow";
            return View();
        }

        /// <summary>
        /// 验证码图片接口（GET /console/invite/captcha）：算术验证码（图片显示算式、输入结果）。
        /// 与版权投诉页 CaptchaHelper 用法一致：Session 存 int 结果（SessionHelper 走 JSON 序列化，存 string 会带引号）。
        /// </summary>
        [HttpGet]
        [Route("console/invite/captcha")]
        [Route("Console/InviteSearch/Captcha")]
        [SupportedOSPlatform("windows")]
        public IActionResult Captcha()
        {
            Tuple<string, int> captchaCode = CaptchaHelper.GetCaptchaCode();
            byte[] bytes = CaptchaHelper.CreateCaptchaImage(captchaCode.Item1);
            new SessionHelper().WriteSession(InviteCaptchaSessionKey, captchaCode.Item2);
            Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
            return File(bytes, "image/jpeg");
        }

        /// <summary>AJAX 查询：后端再次校验手机号格式与验证码 → 调 tg 接口 → 落库查询记录 → 返回结果。</summary>
        /// <remarks>
        /// 该 Action 使用特性路由（Attribute Routing）：一旦 Action 上存在特性路由，就不再参与约定路由，
        /// 因此必须显式声明 /console/invite/query，否则前端 Ajax 调用会 404。
        /// </remarks>
        [HttpPost]
        [Route("console/invite/query")]
        public async Task<IActionResult> Query(string keywords, string captcha)
        {
            if (string.IsNullOrWhiteSpace(keywords) || !Regex.IsMatch(keywords.Trim(), MobilePattern))
            {
                return Json(new { success = false, msg = "请输入正确的 11 位手机号", count = 0, isInvite = false, list = new List<TeamMemberInfo>() });
            }
            keywords = keywords.Trim();

            // 验证码一次性：无论校验是否通过都从 Session 移除，避免重复提交
            SessionHelper session = new SessionHelper();
            string sessionCode = session.GetSession(InviteCaptchaSessionKey);
            session.RemoveSession(InviteCaptchaSessionKey);
            if (string.IsNullOrEmpty(captcha) || string.IsNullOrEmpty(captcha.Trim()))
            {
                return Json(new { success = false, msg = "请填写验证码", count = 0, isInvite = false, list = new List<TeamMemberInfo>() });
            }
            if (string.IsNullOrEmpty(sessionCode))
            {
                return Json(new { success = false, msg = "验证码已失效，请刷新验证码后重试", count = 0, isInvite = false, list = new List<TeamMemberInfo>() });
            }
            if (!string.Equals(captcha.Trim(), sessionCode, StringComparison.OrdinalIgnoreCase))
            {
                return Json(new { success = false, msg = "验证码错误，请重新输入", count = 0, isInvite = false, list = new List<TeamMemberInfo>() });
            }

            var result = await TeamSearchService.QueryAsync(keywords);
            if (!result.Ok)
            {
                // 查询失败也落一条记录（msg 记录失败原因），便于后台"查询记录"追踪
                await AddLogQuietly(keywords, false, 0, result.Error ?? "查询失败", null);
                return Json(new
                {
                    success = false,
                    msg = result.Error ?? "查询失败",
                    count = 0,
                    isInvite = false,
                    list = new List<TeamMemberInfo>()
                });
            }

            // 查询成功：落库完整 data JSON，记录是否邀请（count>=1）
            await AddLogQuietly(keywords, result.IsInvite, result.Count, result.Msg, result.DataJson);

            return Json(new
            {
                success = true,
                msg = result.Msg,
                count = result.Count,
                isInvite = result.IsInvite,
                zxCount = result.ZxCount,
                isAllInvite = result.IsAllInvite,
                list = result.Members
            });
        }

        /// <summary>落库查询记录；写库失败不影响查询结果返回（仅记日志）。</summary>
        private async Task AddLogQuietly(string keywords, bool isInvite, int memberCount, string msg, string dataJson)
        {
            try
            {
                string ip = NetHelper.Ip;
                await new PanInviteSearchBLL().AddRecord(keywords, ip, isInvite, memberCount, msg, dataJson);
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
            }
        }
    }
}