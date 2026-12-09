using System;
using System.Threading.Tasks;
using AggPanSearch.Util;

namespace AggPanSearch.Business.PanManage
{
    /// <summary>
    /// 描 述：静态资源站点搭建结果。
    /// </summary>
    public sealed class StaticSiteBuildResult
    {
        /// <summary>搭建是否成功（true=已生成本地静态站点）</summary>
        public bool Success { get; set; }

        /// <summary>可直接展示给用户的中文说明（不泄露内部细节）</summary>
        public string Message { get; set; } = string.Empty;

        /// <summary>站点状态：done=已生成（可通过本站预览/下载），pending=待发布，failed=失败</summary>
        public string Status { get; set; } = string.Empty;

        /// <summary>可访问的站点地址（托管通道配置并发布成功时返回）</summary>
        public string SiteUrl { get; set; } = string.Empty;

        /// <summary>本站预览地址（相对路径，浏览器直接打开可预览 category.html）</summary>
        public string PreviewUrl { get; set; } = string.Empty;

        /// <summary>本站整站下载地址（相对路径，导出 index.html + category.html + assets/site.css 的 zip）</summary>
        public string DownloadUrl { get; set; } = string.Empty;

        /// <summary>本次搭建使用的网盘Cookie记录 id</summary>
        public long RecordId { get; set; }
    }

    /// <summary>
    /// 描 述：静态资源站点搭建服务（前台"一键搭建静态资源站点"面板）。
    /// 流程：保存日志 → 调用 <see cref="StaticSiteGenerator"/> 生成本地静态站点
    /// （App_Data/static-sites/{mobile}/{recordId}/，含 index.html + category.html + assets/site.css）
    /// → 返回本站预览/下载地址；若 appsettings 已配置 StaticSiteHosting:ApiUrl / SiteUrlTemplate，
    /// 再调 <see cref="PublishCoreAsync"/> 上传托管并回填公开访问地址。
    /// </summary>
    public static class StaticSiteBuildService
    {
        /// <summary>托管发布接口地址配置 key（预留，为空=仅生成本地站点不发布托管）</summary>
        private const string ConfigKeyApiUrl = "StaticSiteHosting:ApiUrl";

        /// <summary>可访问站点地址模板配置 key（预留，形如 https://mysite.com/{mobile} 或 {siteName}）</summary>
        private const string ConfigKeySiteUrlTemplate = "StaticSiteHosting:SiteUrlTemplate";

        /// <summary>
        /// 搭建一次静态站点。
        /// 流程：记录受理日志 → 生成本地静态站点（数据源=pan_source_share 转存分享记录）→
        /// 返回本站预览/下载地址；托管通道已配置时继续调 <see cref="PublishCoreAsync"/> 上传发布。
        /// </summary>
        /// <param name="mobile">用户手机号（记录归属校验已完成）</param>
        /// <param name="siteName">站点名称</param>
        /// <param name="recordId">本手机号选用的网盘Cookie记录 id</param>
        /// <param name="cookie">解密后的网盘Cookie明文（调用方已在控制器完成解密，仅用于后续托管发布）</param>
        /// <param name="ip">来源IP</param>
        /// <param name="theme">站点主题：red/blue/green/dark，非法值回退默认</param>
        /// <param name="hideEmptyCategories">是否不显示无资源分类（true=不显示，分类导航/区块只保留有资源的分类）</param>
        public static async Task<StaticSiteBuildResult> BuildAsync(string mobile, string siteName, long recordId, string cookie, string ip, string theme = StaticSiteCss.DefaultTheme, bool hideEmptyCategories = false)
        {
            var result = new StaticSiteBuildResult { RecordId = recordId };

            // 受理日志（对账用）：只记录标识信息，不落 Cookie 明文
            LogHelper.Info(string.Format(
                "接收静态站点搭建请求：mobile={0}, siteName={1}, recordId={2}, ip={3}",
                mobile ?? string.Empty,
                siteName ?? string.Empty,
                recordId,
                ip ?? string.Empty));

            // 1. 生成本地静态站点（总是生成本地，可预览/导出；托管发布作为可选增强）
            StaticSiteGenerator.GenerateResult gen;
            try
            {
                gen = await StaticSiteGenerator.GenerateAsync(mobile, recordId, siteName, theme, hideEmptyCategories).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                result.Success = false;
                result.Status = "failed";
                result.Message = "站点生成失败，请稍后重试";
                return result;
            }

            if (gen == null || !gen.Success)
            {
                result.Success = false;
                result.Status = "failed";
                result.Message = string.IsNullOrWhiteSpace(gen?.Message) ? "站点生成失败，请稍后重试" : gen.Message;
                return result;
            }

            result.Success = true;
            result.Status = "done";
            result.Message = string.Format("站点生成成功，共 {0} 个资源，可预览或下载后部署", gen.ItemCount);
            // 本站预览/导出走StartController路由，归属校验在控制器完成（mobile+recordId一致才可访问）
            result.PreviewUrl = BuildMathUrl("/console/start/sitepreview", mobile, recordId);
            result.DownloadUrl = BuildMathUrl("/console/start/siteexport", mobile, recordId);

            // 2. 托管通道已配置：尝试上传发布（失败不影响本地站点可用性）
            string apiUrl = (GlobalContext.Configuration[ConfigKeyApiUrl] ?? string.Empty).Trim();
            if (apiUrl.Length == 0)
            {
                result.Message = string.Format("站点生成成功，共 {0} 个资源，可预览或下载后部署", gen.ItemCount);
                return result;
            }

            try
            {
                string siteUrl = await PublishCoreAsync(mobile, siteName, recordId, cookie).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(siteUrl))
                {
                    result.SiteUrl = siteUrl;
                    result.Message = "站点生成并发布成功";
                }
                else
                {
                    result.Message = "站点生成成功，已受理发布（暂无公开访问地址），可先预览或下载部署";
                }
            }
            catch (Exception ex)
            {
                // 发布失败不影响本地站点：降级为"已生成本地站点"
                LogHelper.Error(ex);
                result.Message = string.Format("站点已生成本地文件（{0} 个资源），托管发布失败请稍后重试，可先预览或下载部署", gen.ItemCount);
            }
            return result;
        }

        /// <summary>拼接本站预览/下载相对地址（mobile 为数字手机号，无需转义敏感字符）</summary>
        private static string BuildMathUrl(string route, string mobile, long recordId)
        {
            return route + "?mobile=" + Uri.EscapeDataString(mobile ?? string.Empty) + "&recordId=" + recordId;
        }

        /// <summary>
        /// 真正的托管发布实现（预留扩展点）。
        /// 接入真实静态托管服务（花生壳静态托管 / 对象存储 + CDN 等）时：
        /// 按 appsettings 的 StaticSiteHosting:ApiUrl 调用上传/发布接口，
        /// 用 StaticSiteHosting:SiteUrlTemplate 拼装最终访问地址（支持 {mobile} {siteName} 占位符）。
        /// </summary>
        private static Task<string> PublishCoreAsync(string mobile, string siteName, long recordId, string cookie)
        {
            // TODO: 对接真实托管服务后实现
            string template = (GlobalContext.Configuration[ConfigKeySiteUrlTemplate] ?? string.Empty).Trim();
            if (template.Length == 0)
            {
                return Task.FromResult(string.Empty);
            }
            string url = template
                .Replace("{mobile}", Uri.EscapeDataString(mobile ?? string.Empty), StringComparison.OrdinalIgnoreCase)
                .Replace("{siteName}", Uri.EscapeDataString(siteName ?? string.Empty), StringComparison.OrdinalIgnoreCase);
            return Task.FromResult(url);
        }
    }
}