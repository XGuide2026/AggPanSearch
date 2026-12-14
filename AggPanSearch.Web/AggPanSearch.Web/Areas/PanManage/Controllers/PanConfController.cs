using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Linq;
using System.Web;
using System.IO;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using AggPanSearch.Util;
using AggPanSearch.Util.Model;
using AggPanSearch.Entity;
using AggPanSearch.Model;
using AggPanSearch.Web.Controllers;
using AggPanSearch.Entity.PanManage;
using AggPanSearch.Business.PanManage;
using AggPanSearch.Model.Param.PanManage;
using AggPanSearch.PanTool.Quark;
using AggPanSearch.Web.Areas.UserFrontend.Services;

namespace AggPanSearch.Web.Areas.PanManage.Controllers
{
    /// <summary>
    /// 创 建：admin
    /// 日 期：2026-11-03 03:01
    /// 描 述：控制器类
    /// </summary>
    [Area("PanManage")]
    public class PanConfController :  BaseController
    {
        private PanConfBLL panConfBLL = new PanConfBLL();

        #region 视图功能
        [AuthorizeFilter("pan:panconf:view")]
        public ActionResult PanConfIndex()
        {
            return View();
        }

        /// <summary>
        /// 参数配置列表页（pan_conf 增删改查）
        /// </summary>
        [AuthorizeFilter("pan:panconf:view")]
        public ActionResult PanConfList()
        {
            return View();
        }

        [AuthorizeFilter("pan:panconf:add,pan:panconf:edit")]
        public ActionResult PanConfForm()
        {
            return View();
        }
        #endregion

        #region 获取数据
        [HttpGet]
        [AuthorizeFilter("pan:panconf:search")]
        public async Task<ActionResult> GetListJson(PanConfListParam param)
        {
            TData<List<PanConfEntity>> obj = await panConfBLL.GetList(param);
            return Json(obj);
        }

        [HttpGet]
        [AuthorizeFilter("pan:panconf:search")]
        public async Task<ActionResult> GetPageListJson(PanConfListParam param, Pagination pagination)
        {
            TData<List<PanConfEntity>> obj = await panConfBLL.GetPageList(param, pagination);
            return Json(obj);
        }

        [HttpGet]
        public async Task<ActionResult> GetFormJson(long id)
        {
            TData<PanConfEntity> obj = await panConfBLL.GetEntity(id);
            return Json(obj);
        }

        [HttpGet]
        [AuthorizeFilter("pan:panconf:search")]
        public async Task<ActionResult> GetConfTypeListJson()
        {
            TData<List<int?>> obj = await panConfBLL.GetConfTypeList();
            return Json(obj);
        }

        /// <summary>
        /// 读取「接口设置」表单回显值（AiConfig 节 + RtbApi 节 + UserConfig.json 用户覆盖后的生效值）。
        /// ApiKey / Cookie / Authorization 按明文回显（仅登录且具备 pan:panconf:search 权限的管理员可读取），
        /// 便于核对与修改；保存时留空仍表示不修改现有值。
        /// </summary>
        [HttpGet]
        [AuthorizeFilter("pan:panconf:search")]
        public ActionResult GetAiConfigJson()
        {
            TData<Dictionary<string, string>> obj = new TData<Dictionary<string, string>>();
            Dictionary<string, string> data = new Dictionary<string, string>();
            try
            {
                IConfiguration ai = GlobalContext.Configuration?.GetSection("AiConfig");
                data["Provider"] = ai?["Provider"] ?? "";
                data["BaseUrl"] = ai?["BaseUrl"] ?? "";
                data["Model"] = ai?["Model"] ?? "";
                data["IntroMaxChars"] = ai?["IntroMaxChars"] ?? "";
                data["TimeoutSeconds"] = ai?["TimeoutSeconds"] ?? "";
                data["MaxTokens"] = ai?["MaxTokens"] ?? "";
                data["IntroPrompt"] = ai?["IntroPrompt"] ?? "";
                data["ApiKey"] = ai?["ApiKey"] ?? "";
                data["HasApiKey"] = string.IsNullOrWhiteSpace(ai?["ApiKey"]) ? "0" : "1";

                IConfiguration rtb = GlobalContext.Configuration?.GetSection("RtbApi");
                data["RtbApiUrl"] = rtb?["ApiUrl"] ?? "";
                data["RtbCookie"] = rtb?["Cookie"] ?? "";
                data["RtbAuthorization"] = rtb?["Authorization"] ?? "";
                // Cookie / Token 最近一次在后台一起修改的时间（由 SaveAiConfigJson 写入 UserConfig.json）
                data["RtbUpdatedAt"] = rtb?["UpdatedAt"]?.ToString() ?? "";
                if (string.IsNullOrEmpty(data["RtbUpdatedAt"]))
                {
                    // 兼容旧版本分别记录的修改时间，取较新者作为显示兜底
                    string cookieAt = rtb?["CookieUpdatedAt"]?.ToString() ?? "";
                    string tokenAt = rtb?["AuthorizationUpdatedAt"]?.ToString() ?? "";
                    data["RtbUpdatedAt"] = string.CompareOrdinal(cookieAt, tokenAt) >= 0 ? cookieAt : tokenAt;
                }
                data["HasRtbCookie"] = string.IsNullOrWhiteSpace(rtb?["Cookie"]) ? "0" : "1";
                data["HasRtbAuthorization"] = string.IsNullOrWhiteSpace(rtb?["Authorization"]) ? "0" : "1";
                obj.Tag = 1;
                obj.Data = data;
            }
            catch (Exception ex)
            {
                obj.Tag = 0;
                obj.Message = "读取 AI 配置失败：" + ex.Message;
            }
            return Json(obj);
        }

        /// <summary>
        /// 读取「网盘Cookie设置 - 夸克Cookie」表单回显值（Quark 节，含 UserConfig.json 用户覆盖后的生效值）。
        /// Cookie 按明文回显（仅登录且具备 pan:panconf:search 权限的管理员可读取），便于核对与修改；
        /// 保存时留空仍表示不修改现有值。
        /// </summary>
        [HttpGet]
        [AuthorizeFilter("pan:panconf:search")]
        public ActionResult GetQuarkConfigJson()
        {
            TData<Dictionary<string, string>> obj = new TData<Dictionary<string, string>>();
            Dictionary<string, string> data = new Dictionary<string, string>();
            try
            {
                IConfiguration quark = GlobalContext.Configuration?.GetSection("Quark");
                data["Cookie"] = quark?["Cookie"] ?? "";
                // Cookie 最近一次在后台页面修改的时间（由 SaveQuarkConfigJson 写入 UserConfig.json）
                data["CookieUpdatedAt"] = quark?["CookieUpdatedAt"] ?? "";
                data["HasCookie"] = string.IsNullOrWhiteSpace(quark?["Cookie"]) ? "0" : "1";
                obj.Tag = 1;
                obj.Data = data;
            }
            catch (Exception ex)
            {
                obj.Tag = 0;
                obj.Message = "读取夸克 Cookie 配置失败：" + ex.Message;
            }
            return Json(obj);
        }

        /// <summary>
        /// 测试夸克 Cookie 是否有效：用请求提交的值（留空则用当前生效配置）调用夸克接口校验登录态。
        /// 返回 Valid=1 有效 / Valid=0 无效，Message 为可直接展示的中文说明（有效时附带账号信息摘要）；
        /// 不落库、不回传 Cookie 明文。
        /// </summary>
        [HttpPost]
        [AuthorizeFilter("pan:panconf:search")]
        public async Task<ActionResult> TestQuarkCookieJson([FromBody] QuarkConfigInput input)
        {
            TData<Dictionary<string, string>> obj = new TData<Dictionary<string, string>>();
            Dictionary<string, string> data = new Dictionary<string, string>();
            // 是否检测当前生效配置：输入框留空或用生效值时，结果才持久化到 UserConfig.json（供首页「状态信息」展示）；
            // 用未保存的新值测试时不持久化，避免首页显示与实际生效配置不符的结果
            string currentCookie = (GlobalContext.Configuration["Quark:Cookie"] ?? "").Trim();
            string cookie = string.IsNullOrWhiteSpace(input?.Cookie)
                ? currentCookie
                : input.Cookie.Trim();
            bool testingEffective = string.IsNullOrWhiteSpace(input?.Cookie)
                || string.Equals(cookie, currentCookie, StringComparison.Ordinal);
            try
            {
                if (cookie.Length == 0)
                {
                    data["Valid"] = "0";
                    data["Message"] = "未配置夸克 Cookie，请先填写并保存";
                    obj.Tag = 1;
                    obj.Data = data;
                    return Json(obj);
                }

                string summary = await new QuarkPanClient(cookie).CheckCookieAsync(default).ConfigureAwait(false);
                data["Valid"] = "1";
                data["Message"] = "夸克 Cookie 有效（" + summary + "）";
                if (testingEffective)
                {
                    SaveQuarkCheckState(data["Valid"], data["Message"]);
                }
                obj.Tag = 1;
                obj.Data = data;
            }
            catch (QuarkPanException ex)
            {
                data["Valid"] = "0";
                data["Message"] = "夸克 Cookie 无效：" + ex.Message;
                if (testingEffective)
                {
                    SaveQuarkCheckState(data["Valid"], data["Message"]);
                }
                obj.Tag = 1;
                obj.Data = data;
            }
            catch (Exception ex)
            {
                obj.Tag = 0;
                obj.Message = "检测失败：" + ex.Message;
            }
            return Json(obj);
        }

        /// <summary>
        /// 测试「下级查询接口」的 Cookie / 鉴权 Token 是否有效：
        /// 用请求提交的值（留空则用当前生效配置）实际调用一次 tg.bd.cn 的下级查询接口。
        /// 返回 Valid=1 有效 / Valid=0 无效，Message 为可直接展示的中文说明；不落库、不回传凭证明文。
        /// 单次最长约 40 秒（Playwright 串行执行），调用较慢时前端需放宽超时。
        /// </summary>
        [HttpPost]
        [AuthorizeFilter("pan:panconf:search")]
        public async Task<ActionResult> TestRtbApiJson([FromBody] RtbApiTestInput input)
        {
            TData<Dictionary<string, string>> obj = new TData<Dictionary<string, string>>();
            Dictionary<string, string> data = new Dictionary<string, string>();
            // 是否检测当前生效配置：输入框留空或填的都是生效值时，结果才持久化到 UserConfig.json（供首页「状态信息」展示）；
            // 用未保存的新值测试时不持久化，避免首页显示与实际生效配置不符的结果
            string currentCookie = (GlobalContext.Configuration["RtbApi:Cookie"] ?? "").Trim();
            string currentToken = (GlobalContext.Configuration["RtbApi:Authorization"] ?? "").Trim();
            string cookie = string.IsNullOrWhiteSpace(input?.Cookie)
                ? currentCookie
                : input.Cookie.Trim();
            string token = string.IsNullOrWhiteSpace(input?.Authorization)
                ? currentToken
                : input.Authorization.Trim();
            bool testingEffective = (string.IsNullOrWhiteSpace(input?.Cookie) && string.IsNullOrWhiteSpace(input?.Authorization))
                || (string.Equals(cookie, currentCookie, StringComparison.Ordinal) && string.Equals(token, currentToken, StringComparison.Ordinal));
            try
            {
                if (cookie.Length == 0)
                {
                    data["Valid"] = "0";
                    data["Message"] = "未配置 Cookie，请先填写并保存";
                    obj.Tag = 1;
                    obj.Data = data;
                    return Json(obj);
                }

                TeamSearchResult result = await TeamSearchService.VerifyAsync(cookie, token);
                data["ApiCode"] = result.ApiCode.ToString();
                if (result.Ok)
                {
                    data["Valid"] = "1";
                    data["Message"] = string.IsNullOrWhiteSpace(result.Msg)
                        ? "Cookie / 鉴权 Token 有效"
                        : "Cookie / 鉴权 Token 有效（" + result.Msg + "）";
                }
                else
                {
                    data["Valid"] = "0";
                    data["Message"] = "Cookie / 鉴权 Token 无效：" +
                        (string.IsNullOrWhiteSpace(result.Error) ? "接口未返回成功" : result.Error);
                }
                if (testingEffective)
                {
                    SaveRtbCheckState(data["Valid"], data["Message"]);
                }
                obj.Tag = 1;
                obj.Data = data;
            }
            catch (Exception ex)
            {
                obj.Tag = 0;
                obj.Message = "测试失败：" + ex.Message;
            }
            return Json(obj);
        }

        /// <summary>
        /// 读取 UserConfig.json，执行 mutate 修改后原子写回；写失败静默（不影响检测结果返回）。
        /// </summary>
        private void UpdateUserConfig(Action<JObject> mutate)
        {
            try
            {
                string filePath = UserConfigStore.GetFilePath();
                // 首次切换后自动迁移旧位置配置数据（幂等，失败仅记日志）
                UserConfigStore.EnsureMigrated();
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
                mutate(root);
                string tmpPath = filePath + ".tmp";
                System.IO.File.WriteAllText(tmpPath, root.ToString(Formatting.Indented), Encoding.UTF8);
                if (System.IO.File.Exists(filePath))
                {
                    System.IO.File.Delete(filePath);
                }
                System.IO.File.Move(tmpPath, filePath);
            }
            catch
            {
                // 检测状态写入失败不阻塞检测结果返回
            }
        }

        /// <summary>把夸克 Cookie 的最近检测结果写入 UserConfig.json 的 Quark 节（CheckValid / CheckMessage / CheckTime）</summary>
        private void SaveQuarkCheckState(string valid, string message)
        {
            string nowText = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            UpdateUserConfig(root =>
            {
                JObject quark = root["Quark"] as JObject;
                if (quark == null)
                {
                    quark = new JObject();
                    root["Quark"] = quark;
                }
                quark["CheckValid"] = valid;
                quark["CheckMessage"] = message ?? "";
                quark["CheckTime"] = nowText;
            });
        }

        /// <summary>把下级查询接口的最近检测结果写入 UserConfig.json 的 RtbApi 节（CheckValid / CheckMessage / CheckTime）</summary>
        private void SaveRtbCheckState(string valid, string message)
        {
            string nowText = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            UpdateUserConfig(root =>
            {
                JObject rtb = root["RtbApi"] as JObject;
                if (rtb == null)
                {
                    rtb = new JObject();
                    root["RtbApi"] = rtb;
                }
                rtb["CheckValid"] = valid;
                rtb["CheckMessage"] = message ?? "";
                rtb["CheckTime"] = nowText;
            });
        }
        #endregion

        #region 提交数据
        [HttpPost]
        [AuthorizeFilter("pan:panconf:add,pan:panconf:edit")]
        public async Task<ActionResult> SaveFormJson(PanConfEntity entity)
        {
            TData<string> obj = await panConfBLL.SaveForm(entity);
            if (obj.Tag == 1)
            {
                // 前台配置有 30 秒进程内缓存，保存后立即失效，避免修改后需要等待
                UserFrontendService.InvalidateCache();
            }
            return Json(obj);
        }

        [HttpPost]
        [AuthorizeFilter("pan:panconf:delete")]
        public async Task<ActionResult> DeleteFormJson(string ids)
        {
            TData obj = await panConfBLL.DeleteForm(ids);
            if (obj.Tag == 1)
            {
                // 前台配置有 30 秒进程内缓存，删除后立即失效
                UserFrontendService.InvalidateCache();
            }
            return Json(obj);
        }

        [HttpPost]
        [AuthorizeFilter("pan:panconf:add,pan:panconf:edit")]
        public async Task<ActionResult> SaveBatchJson([FromBody] List<PanConfEntity> entities)
        {
            TData obj = await panConfBLL.SaveBatch(entities);
            if (obj.Tag == 1)
            {
                // 前台配置有 30 秒进程内缓存，保存后立即失效
                UserFrontendService.InvalidateCache();
            }
            return Json(obj);
        }

        /// <summary>
        /// 保存「接口设置」到 UserConfig.json（原 AiConfig.User.json）：
        /// - 独立覆盖文件（挂在配置加载链最后、优先级最高），不修改带注释的 appsettings.*.json
        /// - 同时维护 AiConfig 与 RtbApi 两个节；Program.cs 已配置 reloadOnChange，保存后即时热重载，无需重启
        /// - ApiKey 留空表示不修改、沿用现有值；RtbApi 的 Cookie / Authorization 必须成对修改（同时留空表示不修改），
        ///   页面上按明文回显，便于核对
        /// </summary>
        [HttpPost]
        [AuthorizeFilter("pan:panconf:add,pan:panconf:edit")]
        public ActionResult SaveAiConfigJson([FromBody] AiConfigInput input)
        {
            TData obj = new TData();
            try
            {
                if (input == null)
                {
                    input = new AiConfigInput();
                }
                string dir = GlobalContext.HostingEnvironment.ContentRootPath;
                string filePath = UserConfigStore.GetFilePath();
                // 首次切换后自动迁移旧位置配置数据（幂等，失败仅记日志）
                UserConfigStore.EnsureMigrated();
                // 旧文件名兼容：若仅存在旧的 AiConfig.User.json 则先迁移内容，避免历史保存值丢失
                string legacyPath = System.IO.Path.Combine(dir, "AiConfig.User.json");
                if (!System.IO.File.Exists(filePath) && System.IO.File.Exists(legacyPath))
                {
                    System.IO.File.Copy(legacyPath, filePath);
                }

                JObject root = new JObject();
                if (System.IO.File.Exists(filePath))
                {
                    try
                    {
                        root = JObject.Parse(System.IO.File.ReadAllText(filePath, Encoding.UTF8));
                    }
                    catch
                    {
                        // 文件损坏时重建，不阻塞保存
                        root = new JObject();
                    }
                }

                // ---- AiConfig ----
                JObject ai = root["AiConfig"] as JObject;
                if (ai == null)
                {
                    ai = new JObject();
                    root["AiConfig"] = ai;
                }

                ai["Provider"] = (input.Provider ?? "").Trim();
                ai["BaseUrl"] = (input.BaseUrl ?? "").Trim();
                ai["Model"] = (input.Model ?? "").Trim();
                // ApiKey 留空则保留现有配置值；填了才覆盖（敏感字段不做非空校验，由 AI 调用方兜底报错）
                if (!string.IsNullOrWhiteSpace(input.ApiKey))
                {
                    ai["ApiKey"] = input.ApiKey.Trim();
                }
                ai["IntroMaxChars"] = (input.IntroMaxChars ?? "").Trim();
                ai["TimeoutSeconds"] = (input.TimeoutSeconds ?? "").Trim();
                ai["MaxTokens"] = (input.MaxTokens ?? "").Trim();
                ai["IntroPrompt"] = input.IntroPrompt ?? "";

                // ---- RtbApi（tg.bd.cn 团队查询接口）----
                JObject rtb = root["RtbApi"] as JObject;
                if (rtb == null)
                {
                    rtb = new JObject();
                    root["RtbApi"] = rtb;
                }
                rtb["ApiUrl"] = (input.RtbApiUrl ?? "").Trim();
                string nowText = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                // 当前生效值（可能来自 appsettings，也可能来自上次保存的 UserConfig.json）
                string currentCookie = (GlobalContext.Configuration["RtbApi:Cookie"] ?? "").Trim();
                string currentToken = (GlobalContext.Configuration["RtbApi:Authorization"] ?? "").Trim();
                // Cookie / Token 必须成对修改：同时留空表示不修改；只填一项则拒绝保存
                bool hasRtbCookie = !string.IsNullOrWhiteSpace(input.RtbCookie);
                bool hasRtbToken = !string.IsNullOrWhiteSpace(input.RtbAuthorization);
                if (hasRtbCookie != hasRtbToken)
                {
                    obj.Tag = 0;
                    obj.Message = "Cookie 与鉴权 Token 必须一起修改才能保存（同时留空表示不修改）";
                    return Json(obj);
                }
                if (hasRtbCookie)
                {
                    rtb["Cookie"] = input.RtbCookie.Trim();
                    rtb["Authorization"] = input.RtbAuthorization.Trim();
                    // 修改时间：值有变化时刷新；值未变但历史从未记录过（首次保存）时补记当前时间，
                    // 保证「未改动直接保存」也能看到时间，重复保存同一值不会反复重置
                    bool valueChanged = !string.Equals(input.RtbCookie.Trim(), currentCookie, StringComparison.Ordinal)
                        || !string.Equals(input.RtbAuthorization.Trim(), currentToken, StringComparison.Ordinal);
                    if (valueChanged || string.IsNullOrWhiteSpace(rtb["UpdatedAt"]?.ToString()))
                    {
                        rtb["UpdatedAt"] = nowText;
                    }
                }

                // 原子写：先写临时文件再替换，避免进程被杀留下半个 JSON
                string tmpPath = filePath + ".tmp";
                System.IO.File.WriteAllText(tmpPath, root.ToString(Formatting.Indented), Encoding.UTF8);
                if (System.IO.File.Exists(filePath))
                {
                    System.IO.File.Delete(filePath);
                }
                System.IO.File.Move(tmpPath, filePath);

                // 旧文件名已成功迁移并写入，删除遗留文件避免下次保存重复迁移
                if (System.IO.File.Exists(legacyPath))
                {
                    System.IO.File.Delete(legacyPath);
                }

                obj.Tag = 1;
                obj.Message = "保存成功，配置已即时生效";
            }
            catch (Exception ex)
            {
                obj.Tag = 0;
                obj.Message = "保存 AI 配置失败：" + ex.Message;
            }
            return Json(obj);
        }

        /// <summary>
        /// 保存「网盘Cookie设置 - 夸克Cookie」到 UserConfig.json 的 Quark 节（与 AiConfig / RtbApi 同文件）：
        /// - Cookie 留空表示不修改、沿用现有值（页面上按明文回显，便于核对）
        /// - 修改时间：值有变化时刷新；值未变但历史从未记录过（首次保存）时补记当前时间
        /// - 不修改带注释的 appsettings.*.json，Program.cs 已配置 reloadOnChange，保存后即时热重载
        /// </summary>
        [HttpPost]
        [AuthorizeFilter("pan:panconf:add,pan:panconf:edit")]
        public ActionResult SaveQuarkConfigJson([FromBody] QuarkConfigInput input)
        {
            TData obj = new TData();
            try
            {
                if (input == null)
                {
                    input = new QuarkConfigInput();
                }
                string dir = GlobalContext.HostingEnvironment.ContentRootPath;
                string filePath = UserConfigStore.GetFilePath();
                // 首次切换后自动迁移旧位置配置数据（幂等，失败仅记日志）
                UserConfigStore.EnsureMigrated();
                // 旧文件名兼容：若仅存在旧的 AiConfig.User.json 则先迁移内容，避免历史保存值丢失
                string legacyPath = System.IO.Path.Combine(dir, "AiConfig.User.json");
                if (!System.IO.File.Exists(filePath) && System.IO.File.Exists(legacyPath))
                {
                    System.IO.File.Copy(legacyPath, filePath);
                }

                JObject root = new JObject();
                if (System.IO.File.Exists(filePath))
                {
                    try
                    {
                        root = JObject.Parse(System.IO.File.ReadAllText(filePath, Encoding.UTF8));
                    }
                    catch
                    {
                        // 文件损坏时重建，不阻塞保存
                        root = new JObject();
                    }
                }

                JObject quark = root["Quark"] as JObject;
                if (quark == null)
                {
                    quark = new JObject();
                    root["Quark"] = quark;
                }
                string nowText = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                // 当前生效值（可能来自 appsettings，也可能来自上次保存的 UserConfig.json）
                string currentCookie = (GlobalContext.Configuration["Quark:Cookie"] ?? "").Trim();
                // 修改时间：值有变化时刷新；值未变但历史从未记录过（首次保存）时补记当前时间，
                // 保证「未改动直接保存」也能看到时间，重复保存同一值不会反复重置
                if (!string.IsNullOrWhiteSpace(input.Cookie))
                {
                    quark["Cookie"] = input.Cookie.Trim();
                }
                string effectiveCookie = string.IsNullOrWhiteSpace(input.Cookie) ? currentCookie : input.Cookie.Trim();
                if (effectiveCookie.Length > 0 &&
                    (string.IsNullOrWhiteSpace(quark["CookieUpdatedAt"]?.ToString()) ||
                     !string.Equals(effectiveCookie, currentCookie, StringComparison.Ordinal)))
                {
                    quark["CookieUpdatedAt"] = nowText;
                }

                // 原子写：先写临时文件再替换，避免进程被杀留下半个 JSON
                string tmpPath = filePath + ".tmp";
                System.IO.File.WriteAllText(tmpPath, root.ToString(Formatting.Indented), Encoding.UTF8);
                if (System.IO.File.Exists(filePath))
                {
                    System.IO.File.Delete(filePath);
                }
                System.IO.File.Move(tmpPath, filePath);

                // 旧文件名已成功迁移并写入，删除遗留文件避免下次保存重复迁移
                if (System.IO.File.Exists(legacyPath))
                {
                    System.IO.File.Delete(legacyPath);
                }

                obj.Tag = 1;
                obj.Message = "保存成功，配置已即时生效";
            }
            catch (Exception ex)
            {
                obj.Tag = 0;
                obj.Message = "保存夸克 Cookie 配置失败：" + ex.Message;
            }
            return Json(obj);
        }

        /// <summary>
        /// 保存「下级查询接口」配置到 UserConfig.json 的 RtbApi 节（与 AiConfig 节互不影响）：
        /// - 仅更新 RtbApi 节（ApiUrl / Cookie / Authorization），不动 AiConfig 节，供首页快捷面板单独保存使用
        /// - Cookie / Authorization 必须成对修改（同时留空表示不修改），页面上按明文回显，便于核对
        /// - 修改时间：成对保存且值有变化时刷新单一修改时间；值未变但历史从未记录过（首次保存）时补记当前时间
        /// - 不修改带注释的 appsettings.*.json，Program.cs 已配置 reloadOnChange，保存后即时热重载
        /// </summary>
        [HttpPost]
        [AuthorizeFilter("pan:panconf:add,pan:panconf:edit")]
        public ActionResult SaveRtbApiJson([FromBody] RtbApiInput input)
        {
            TData obj = new TData();
            try
            {
                if (input == null)
                {
                    input = new RtbApiInput();
                }
                string dir = GlobalContext.HostingEnvironment.ContentRootPath;
                string filePath = UserConfigStore.GetFilePath();
                // 首次切换后自动迁移旧位置配置数据（幂等，失败仅记日志）
                UserConfigStore.EnsureMigrated();
                // 旧文件名兼容：若仅存在旧的 AiConfig.User.json 则先迁移内容，避免历史保存值丢失
                string legacyPath = System.IO.Path.Combine(dir, "AiConfig.User.json");
                if (!System.IO.File.Exists(filePath) && System.IO.File.Exists(legacyPath))
                {
                    System.IO.File.Copy(legacyPath, filePath);
                }

                JObject root = new JObject();
                if (System.IO.File.Exists(filePath))
                {
                    try
                    {
                        root = JObject.Parse(System.IO.File.ReadAllText(filePath, Encoding.UTF8));
                    }
                    catch
                    {
                        // 文件损坏时重建，不阻塞保存
                        root = new JObject();
                    }
                }

                // ---- RtbApi（tg.bd.cn 团队查询接口）----
                JObject rtb = root["RtbApi"] as JObject;
                if (rtb == null)
                {
                    rtb = new JObject();
                    root["RtbApi"] = rtb;
                }
                rtb["ApiUrl"] = (input.RtbApiUrl ?? "").Trim();
                string nowText = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                // 当前生效值（可能来自 appsettings，也可能来自上次保存的 UserConfig.json）
                string currentCookie = (GlobalContext.Configuration["RtbApi:Cookie"] ?? "").Trim();
                string currentToken = (GlobalContext.Configuration["RtbApi:Authorization"] ?? "").Trim();
                // Cookie / Token 必须成对修改：同时留空表示不修改；只填一项则拒绝保存
                bool hasRtbCookie = !string.IsNullOrWhiteSpace(input.RtbCookie);
                bool hasRtbToken = !string.IsNullOrWhiteSpace(input.RtbAuthorization);
                if (hasRtbCookie != hasRtbToken)
                {
                    obj.Tag = 0;
                    obj.Message = "Cookie 与鉴权 Token 必须一起修改才能保存（同时留空表示不修改）";
                    return Json(obj);
                }
                if (hasRtbCookie)
                {
                    rtb["Cookie"] = input.RtbCookie.Trim();
                    rtb["Authorization"] = input.RtbAuthorization.Trim();
                    // 修改时间：值有变化时刷新；值未变但历史从未记录过（首次保存）时补记当前时间，
                    // 保证「未改动直接保存」也能看到时间，重复保存同一值不会反复重置
                    bool valueChanged = !string.Equals(input.RtbCookie.Trim(), currentCookie, StringComparison.Ordinal)
                        || !string.Equals(input.RtbAuthorization.Trim(), currentToken, StringComparison.Ordinal);
                    if (valueChanged || string.IsNullOrWhiteSpace(rtb["UpdatedAt"]?.ToString()))
                    {
                        rtb["UpdatedAt"] = nowText;
                    }
                }

                // 原子写：先写临时文件再替换，避免进程被杀留下半个 JSON
                string tmpPath = filePath + ".tmp";
                System.IO.File.WriteAllText(tmpPath, root.ToString(Formatting.Indented), Encoding.UTF8);
                if (System.IO.File.Exists(filePath))
                {
                    System.IO.File.Delete(filePath);
                }
                System.IO.File.Move(tmpPath, filePath);

                // 旧文件名已成功迁移并写入，删除遗留文件避免下次保存重复迁移
                if (System.IO.File.Exists(legacyPath))
                {
                    System.IO.File.Delete(legacyPath);
                }

                obj.Tag = 1;
                obj.Message = "保存成功，配置已即时生效";
            }
            catch (Exception ex)
            {
                obj.Tag = 0;
                obj.Message = "保存下级查询接口配置失败：" + ex.Message;
            }
            return Json(obj);
        }
        #endregion
    }

    /// <summary>「基础设置 - 接口设置」表单输入（对应 appsettings AiConfig 节字段）。</summary>
    public class AiConfigInput
    {
        /// <summary>厂商标识，留空表示使用默认厂商（deepseek）。</summary>
        public string Provider { get; set; }

        /// <summary>接口地址，留空使用厂商默认值。</summary>
        public string BaseUrl { get; set; }

        /// <summary>模型名，留空使用厂商默认值。</summary>
        public string Model { get; set; }

        /// <summary>API Key，留空保存表示不修改现有值。</summary>
        public string ApiKey { get; set; }

        /// <summary>资源介绍字数上限（逗号分隔多个候选时随机取一）。</summary>
        public string IntroMaxChars { get; set; }

        /// <summary>请求超时秒数。</summary>
        public string TimeoutSeconds { get; set; }

        /// <summary>最大生成 tokens 数。</summary>
        public string MaxTokens { get; set; }

        /// <summary>资源介绍提示词模板。</summary>
        public string IntroPrompt { get; set; }

        /// <summary>tg.bd.cn 团队查询接口地址（RtbApi:ApiUrl），留空用默认地址。</summary>
        public string RtbApiUrl { get; set; }

        /// <summary>tg.bd.cn 接口 Cookie（RtbApi:Cookie），须与鉴权 Token 成对修改（同时留空表示不修改）。</summary>
        public string RtbCookie { get; set; }

        /// <summary>tg.bd.cn 接口鉴权 Token（RtbApi:Authorization），须与 Cookie 成对修改（同时留空表示不修改）。</summary>
        public string RtbAuthorization { get; set; }
    }

    /// <summary>「下级查询接口」连接测试输入：两个字段留空表示用当前生效配置。</summary>
    public class RtbApiTestInput
    {
        public string Cookie { get; set; }
        public string Authorization { get; set; }
    }

    /// <summary>「网盘Cookie设置 - 夸克Cookie」输入：Cookie 留空表示用当前生效值。</summary>
    public class QuarkConfigInput
    {
        public string Cookie { get; set; }
    }

    /// <summary>「下级查询接口」独立保存输入：仅更新 RtbApi 节，Cookie / Authorization 须成对修改（同时留空表示不修改）。</summary>
    public class RtbApiInput
    {
        /// <summary>tg.bd.cn 团队查询接口地址（RtbApi:ApiUrl），留空用默认地址。</summary>
        public string RtbApiUrl { get; set; }

        /// <summary>tg.bd.cn 接口 Cookie（RtbApi:Cookie），须与鉴权 Token 成对修改（同时留空表示不修改）。</summary>
        public string RtbCookie { get; set; }

        /// <summary>tg.bd.cn 接口鉴权 Token（RtbApi:Authorization），须与 Cookie 成对修改（同时留空表示不修改）。</summary>
        public string RtbAuthorization { get; set; }
    }
}
