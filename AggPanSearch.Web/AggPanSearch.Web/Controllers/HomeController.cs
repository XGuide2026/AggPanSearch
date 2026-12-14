using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;
using AggPanSearch.Business.OrganizationManage;
using AggPanSearch.Business.SystemManage;
using AggPanSearch.Entity.SystemManage;
using AggPanSearch.Enum;
using AggPanSearch.IdGenerator;
using AggPanSearch.Model.Result;
using AggPanSearch.Util.Extension;
using AggPanSearch.Web.Code;
using AggPanSearch.Web.ViewComponents;
using AggPanSearch.Util.Model;
using AggPanSearch.Util;
using AggPanSearch.Entity.OrganizationManage;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using System.Runtime.Versioning;

namespace AggPanSearch.Web.Controllers
{
    public class HomeController : BaseController
    {
        private UserBLL userBLL = new UserBLL();
        private LogLoginBLL logLoginBLL = new LogLoginBLL();

        #region 视图功能
        [HttpGet]
        [AuthorizeFilter]
        public IActionResult Index()
        {
            // 菜单与外壳统一由 _Index 布局渲染，首页直接显示欢迎页
            return View("Welcome");
        }

        [HttpGet]
        [AuthorizeFilter]
        public IActionResult Welcome()
        {
            return View();
        }

        [HttpGet]
        public IActionResult Login()
        {
            if (GlobalContext.SystemConfig.Demo)
            {
                ViewBag.UserName = "AggPanSearch";
                ViewBag.Password = "AggPanSearch";
            }
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> LoginOffJson()
        {
            OperatorInfo user = await Operator.Instance.Current();
            if (user != null)
            {
                #region 退出系统
                // 如果不允许同一个用户多次登录，当用户登出的时候，就不在线了
                if (!GlobalContext.SystemConfig.LoginMultiple)
                {
                    await userBLL.UpdateUser(new UserEntity { Id = user.UserId, IsOnline = 0 });
                }

                // 登出日志
                await logLoginBLL.SaveForm(new LogLoginEntity
                {
                    LogStatus = OperateStatusEnum.Success.ParseToInt(),
                    Remark = "退出系统",
                    IpAddress = NetHelper.Ip,
                    IpLocation = string.Empty,
                    Browser = NetHelper.Browser,
                    OS = NetHelper.GetOSVersion(),
                    ExtraRemark = NetHelper.UserAgent,
                    BaseCreatorId = user.UserId
                });

                Operator.Instance.RemoveCurrent();
                new CookieHelper().RemoveCookie("RememberMe");

                return Json(new TData { Tag = 1 });
                #endregion
            }
            else
            {
                throw new Exception("非法请求");
            }
        }

        [HttpGet]
        public IActionResult NoPermission()
        {
            return View();
        }

        [HttpGet]
        public IActionResult Error(string message)
        {
            ViewBag.Message = message;
            return View();
        }

        [HttpGet]
        public IActionResult Skin()
        {
            return View();
        }
        #endregion

        #region 获取数据
        [SupportedOSPlatform("windows")]
        public IActionResult GetCaptchaImage()
        {
            string sessionId = GlobalContext.ServiceProvider?.GetService<IHttpContextAccessor>().HttpContext.Session.Id;

            Tuple<string, int> captchaCode = CaptchaHelper.GetCaptchaCode();
            byte[] bytes = CaptchaHelper.CreateCaptchaImage(captchaCode.Item1);
            new SessionHelper().WriteSession("CaptchaCode", captchaCode.Item2);
            return File(bytes, @"image/jpeg");
        }

        /// <summary>
        /// 后台首页「状态信息」面板数据：夸克 Cookie / 下级查询接口 的最近检测结果与最后修改时间。
        /// 检测结果由 PanConf 的「有效性检测」（测试当前生效配置时）写入 UserConfig.json，
        /// 打开首页时实时读取展示；从未检测过则对应字段为空，前端显示「尚未检测」。
        /// </summary>
        [HttpGet]
        [AuthorizeFilter]
        public ActionResult GetHomeStatusJson()
        {
            TData<Dictionary<string, string>> obj = new TData<Dictionary<string, string>>();
            Dictionary<string, string> data = new Dictionary<string, string>();
            try
            {
                // 直接读 UserConfig.json（检测结果 / 修改时间由 PanConf 的保存与检测接口写入该文件），
                // 不依赖配置热重载时机，保证打开首页时能立即读到最新持久化结果；文件不存在或损坏时各字段为空
                string dir = GlobalContext.HostingEnvironment.ContentRootPath;
                string filePath = System.IO.Path.Combine(dir, "UserConfig.json");
                JObject root = new JObject();
                if (System.IO.File.Exists(filePath))
                {
                    try
                    {
                        root = JObject.Parse(System.IO.File.ReadAllText(filePath, Encoding.UTF8));
                    }
                    catch
                    {
                        root = new JObject();
                    }
                }

                // 夸克 Cookie
                JObject quark = root["Quark"] as JObject;
                data["QuarkCheckValid"] = quark?["CheckValid"]?.ToString() ?? "";
                data["QuarkCheckMessage"] = quark?["CheckMessage"]?.ToString() ?? "";
                data["QuarkCheckTime"] = quark?["CheckTime"]?.ToString() ?? "";
                data["QuarkUpdatedAt"] = quark?["CookieUpdatedAt"]?.ToString() ?? "";

                // 下级查询接口
                JObject rtb = root["RtbApi"] as JObject;
                data["RtbCheckValid"] = rtb?["CheckValid"]?.ToString() ?? "";
                data["RtbCheckMessage"] = rtb?["CheckMessage"]?.ToString() ?? "";
                data["RtbCheckTime"] = rtb?["CheckTime"]?.ToString() ?? "";
                data["RtbUpdatedAt"] = rtb?["UpdatedAt"]?.ToString() ?? "";
                if (string.IsNullOrEmpty(data["RtbUpdatedAt"]))
                {
                    // 兼容旧版本分别记录的修改时间，取较新者作为显示兜底
                    string cookieAt = rtb?["CookieUpdatedAt"]?.ToString() ?? "";
                    string tokenAt = rtb?["AuthorizationUpdatedAt"]?.ToString() ?? "";
                    data["RtbUpdatedAt"] = string.CompareOrdinal(cookieAt, tokenAt) >= 0 ? cookieAt : tokenAt;
                }
                obj.Tag = 1;
                obj.Data = data;
            }
            catch (Exception ex)
            {
                obj.Tag = 0;
                obj.Message = "读取状态信息失败：" + ex.Message;
            }
            return Json(obj);
        }
        #endregion

        #region 提交数据
        [HttpPost]
        public async Task<IActionResult> LoginJson(string userName, string password, string captchaCode)
        {
            TData obj = new TData();
            if (string.IsNullOrEmpty(captchaCode))
            {
                obj.Message = "验证码不能为空";
                return Json(obj);
            }
            if (captchaCode != new SessionHelper().GetSession("CaptchaCode").ParseToString())
            {
                obj.Message = "验证码错误，请重新输入";
                return Json(obj);
            }
            TData<UserEntity> userObj = await userBLL.CheckLogin(userName, password, (int)PlatformEnum.Web);
            if (userObj.Tag == 1)
            {
                await new UserBLL().UpdateUser(userObj.Data);
                await Operator.Instance.AddCurrent(userObj.Data.WebToken);
                // 每次登录都从开发模式开始，避免上次停留在管理模式
                Response.Cookies.Append(MenuModeHelper.CookieName, MenuModeHelper.DevMode, new CookieOptions
                {
                    Path = "/",
                    Expires = DateTimeOffset.Now.AddDays(30)
                });
            }

            string ip = NetHelper.Ip;
            string browser = NetHelper.Browser;
            string os = NetHelper.GetOSVersion();
            string userAgent = NetHelper.UserAgent;

            Action taskAction = async () =>
            {
                LogLoginEntity logLoginEntity = new LogLoginEntity
                {
                    LogStatus = userObj.Tag == 1 ? OperateStatusEnum.Success.ParseToInt() : OperateStatusEnum.Fail.ParseToInt(),
                    Remark = userObj.Message,
                    IpAddress = ip,
                    IpLocation = IpLocationHelper.GetIpLocation(ip),
                    Browser = browser,
                    OS = os,
                    ExtraRemark = userAgent,
                    BaseCreatorId = userObj.Data?.Id
                };

                // 让底层不用获取HttpContext
                logLoginEntity.BaseCreatorId = logLoginEntity.BaseCreatorId ?? 0;

                await logLoginBLL.SaveForm(logLoginEntity);
            };
            AsyncTaskHelper.StartTask(taskAction);

            obj.Tag = userObj.Tag;
            obj.Message = userObj.Message;
            return Json(obj);
        }
        #endregion
    }
}
