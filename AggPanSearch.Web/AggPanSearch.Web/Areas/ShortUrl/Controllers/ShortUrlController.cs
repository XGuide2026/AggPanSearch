using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using AggPanSearch.Util;
using AggPanSearch.Util.Model;
using AggPanSearch.Web.Controllers;
using AggPanSearch.Entity.PanManage;
using AggPanSearch.Business.PanManage;
using AggPanSearch.Model.Param.PanManage;
using AggPanSearch.PanTool.Quark;
using AggPanSearch.Web.Areas.UserFrontend.Services;

namespace AggPanSearch.Web.Areas.ShortUrl.Controllers
{
    /// <summary>
    /// 描 述：短链接转换控制器（pan_shorturl）
    /// </summary>
    [Area("ShortUrl")]
    public class ShortUrlController : BaseController
    {
        private PanShortUrlBLL panShortUrlBLL = new PanShortUrlBLL();

        /// <summary>读取分享页资源信息的最长等待时间（秒）：超时即取消，避免请求长时间挂起。</summary>
        private const int AnalyzeTimeoutSeconds = 60;

        /// <summary>站点域名解析服务（取后台"网站网址"配置，未配置时回退当前请求域名）</summary>
        private readonly IUserFrontendService _frontendService;

        /// <summary>宿主环境（用于判定是否本机调试）</summary>
        private readonly IWebHostEnvironment _env;

        public ShortUrlController(IUserFrontendService frontendService, IWebHostEnvironment env)
        {
            _frontendService = frontendService;
            _env = env;
        }

        #region 视图功能

        [AuthorizeFilter("shorturl:shorturl:view")]
        public ActionResult ShortUrlIndex()
        {
            return View();
        }

        public ActionResult ShortUrlForm()
        {
            return View();
        }

        #endregion

        #region 获取数据

        [HttpGet]
        [AuthorizeFilter("shorturl:shorturl:search")]
        public async Task<ActionResult> GetPageListJson(PanShortUrlListParam param, Pagination pagination)
        {
            TData<List<PanShortUrlEntity>> obj = await panShortUrlBLL.GetPageList(param, pagination);
            return Json(obj);
        }

        [HttpGet]
        public async Task<ActionResult> GetFormJson(long id)
        {
            TData<PanShortUrlEntity> obj = await panShortUrlBLL.GetEntity(id);
            return Json(obj);
        }

        /// <summary>读取分享页资源信息（只读，不写库）：解析「文件个数 / 文件大小」，供编辑弹窗一键回填。</summary>
        [HttpPost]
        [AuthorizeFilter("shorturl:shorturl:add,shorturl:shorturl:edit")]
        public async Task<ActionResult> ReadShareInfoJson(string netdiskUrl)
        {
            TData<object> obj = new TData<object>();
            string url = (netdiskUrl ?? string.Empty).Trim();
            if (url.Length == 0)
            {
                obj.Tag = 0;
                obj.Message = "请先填写原网盘链接";
                return Json(obj);
            }

            // 与保存同口径校验链接（同时取出链接自带的提取码，交给分析器打开分享页）
            QuarkShareLink link;
            string parseError;
            if (!QuarkShareLink.TryParse(url, out link, out parseError))
            {
                obj.Tag = 0;
                obj.Message = parseError;
                return Json(obj);
            }

            // 打开分享页属耗时操作：服务端限时取消，保证请求有界返回
            using (CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(AnalyzeTimeoutSeconds)))
            {
                try
                {
                    (PanSourceInfoStat stat, string analyzeError) = await QuarkShareInfoAnalyzer
                        .AnalyzeAsync(url, link.Passcode, cts.Token)
                        .ConfigureAwait(false);

                    if (stat == null || !string.IsNullOrEmpty(analyzeError))
                    {
                        obj.Tag = 0;
                        obj.Message = string.IsNullOrEmpty(analyzeError)
                            ? QuarkShareInfoAnalyzer.ErrorNoStat
                            : analyzeError;
                        return Json(obj);
                    }

                    obj.Tag = 1;
                    obj.Message = "已读取资源信息";
                    // 资源大小统一返回 MB 原值（与采集表 pan_source.FileSize 同口径），
                    // 可读文本（如 6.2G）由前端按同一套算法格式化，避免前后端两处换算口径
                    obj.Data = new
                    {
                        FileCount = stat.FileCount,
                        FileSize = stat.FileSize,
                    };
                }
                catch (OperationCanceledException)
                {
                    obj.Tag = 0;
                    obj.Message = "读取超时，请稍后重试";
                }
                catch (Exception ex)
                {
                    // 不向前端暴露内部异常细节
                    LogHelper.Error(ex);
                    obj.Tag = 0;
                    obj.Message = "读取失败，请稍后重试";
                }
            }
            return Json(obj);
        }

        #endregion

        #region 提交数据

        [HttpPost]
        [AuthorizeFilter("shorturl:shorturl:add,shorturl:shorturl:edit")]
        public async Task<ActionResult> SaveFormJson(PanShortUrlEntity entity)
        {
            string netdiskUrl = (entity.NetdiskUrl ?? string.Empty).Trim();
            if (netdiskUrl.Length == 0)
            {
                TData objEmpty = new TData();
                objEmpty.Tag = 0;
                objEmpty.Message = "请填写原网盘链接";
                return Json(objEmpty);
            }

            // 解析夸克分享链接，生成短链接码与完整短链接
            string error;
            QuarkShareLink link;
            if (!QuarkShareLink.TryParse(netdiskUrl, out link, out error))
            {
                TData objError = new TData();
                objError.Tag = 0;
                objError.Message = error;
                return Json(objError);
            }

            // 资源名称留空时回退为 share 标识（仅作默认名称，与短码无关）
            if (string.IsNullOrWhiteSpace(entity.ResourceName))
            {
                entity.ResourceName = link.PwdId;
            }

            entity.NetdiskUrl = netdiskUrl;
            // 短码直接取分享链接的 share 标识（如 /s/967781a4d102 → 967781a4d102），
            // 新增时按该标识判重（禁止重复添加），编辑时 Service 强制沿用原短码；
            // 前端回传的 ShortKey/ShortUrl 一律忽略
            TData<string> obj = await panShortUrlBLL.SaveForm(entity, ResolveBaseUrl() + "/quark/", link.PwdId);
            return Json(obj);
        }

        [HttpPost]
        [AuthorizeFilter("shorturl:shorturl:delete")]
        public async Task<ActionResult> DeleteFormJson(string ids)
        {
            TData obj = await panShortUrlBLL.DeleteForm(ids);
            return Json(obj);
        }

        #endregion

        /// <summary>是否为本机调试访问：开发环境或回环地址（localhost / 127.0.0.1 / ::1）。</summary>
        private bool IsLocalRequest()
        {
            if (_env != null && _env.IsDevelopment())
            {
                return true;
            }
            string host = Request.Host.Host;
            if (string.IsNullOrWhiteSpace(host))
            {
                return false;
            }
            // IPv6 字面量可能带方括号（如 [::1]），统一去掉后比较
            host = host.Trim('[', ']').Trim();
            return host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                   || host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase)
                   || host.Equals("::1", StringComparison.OrdinalIgnoreCase)
                   || host.Equals("0.0.0.0", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>从地址或域名配置中提取纯 host（保留端口，去掉协议与路径）。</summary>
        private static string ExtractHost(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }
            string result = value.Trim();
            int schemeIndex = result.IndexOf("://", StringComparison.Ordinal);
            if (schemeIndex >= 0)
            {
                result = result.Substring(schemeIndex + 3);
            }
            int slashIndex = result.IndexOf('/');
            if (slashIndex >= 0)
            {
                result = result.Substring(0, slashIndex);
            }
            return result.Trim().TrimEnd('/');
        }

        /// <summary>站点裸域名（不含协议，含端口）：本机调试用当前请求域名，否则取后台「网站网址」配置。</summary>
        private string ResolveBaseUrl()
        {
            // 本机调试优先：本地开发时短链接域名应为本机地址 + 端口（如 localhost:5000），
            // 不使用后台配置的生产域名，保证本地可直接访问
            if (IsLocalRequest())
            {
                return Request.Host.Value;
            }

            string webAddress = _frontendService.GetConfig()?.WebAddress;
            if (!string.IsNullOrWhiteSpace(webAddress))
            {
                string host = ExtractHost(webAddress);
                if (host.Length > 0)
                {
                    // 配置只写了 localhost 未带端口时，用当前请求域名补齐端口
                    if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
                    {
                        return Request.Host.Value;
                    }
                    return host;
                }
            }
            return Request.Host.Value;
        }
    }
}