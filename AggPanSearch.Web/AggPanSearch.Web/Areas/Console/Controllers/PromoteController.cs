using Microsoft.AspNetCore.Mvc;
using AggPanSearch.Web.Areas.UserFrontend.Models;
using AggPanSearch.Web.Areas.UserFrontend.Services;

namespace AggPanSearch.Web.Areas.Console.Controllers
{
    /// <summary>
    /// 描 述：前台"高效合规推广"页面。
    /// 拉新流程三步曲之一：多渠道合规推广，让资源被更多人看到。
    /// 页面屏蔽 SEO（noindex，无任何对外入口链接），仅在"下级查询 / 新人快速冷启动"页面步骤条中引用。
    /// </summary>
    [Area("Console")]
    public class PromoteController : Controller
    {
        private readonly IUserFrontendService _service;

        public PromoteController(IUserFrontendService service)
        {
            _service = service;
        }

        private SiteConfig Config => _service.GetConfig();

        /// <summary>高效合规推广页面（短路由 /console/promote，长路由兼容保留）。</summary>
        [HttpGet]
        [Route("console/promote")]
        [Route("Console/Promote/Index")]
        public IActionResult Index()
        {
            SiteConfig config = Config;
            ViewData["Config"] = config;
            ViewData["IsHome"] = false;
            ViewData["Keyword"] = "";
            ViewData["Title"] = "高效合规推广 - " + config.AppName;
            ViewData["SeoTitle"] = "高效合规推广 - " + config.AppName;
            // 屏蔽 SEO：robots 禁止收录；不设置 CanonicalPath / OgImage，避免生成指向本页的规范链接与分享图
            ViewData["RobotsMeta"] = "noindex, nofollow";
            ViewData["CanonicalPath"] = null;
            return View();
        }
    }
}