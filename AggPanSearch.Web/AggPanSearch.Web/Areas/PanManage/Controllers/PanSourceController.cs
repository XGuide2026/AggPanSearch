using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Linq;
using System.Web;
using Microsoft.AspNetCore.Mvc;
using AggPanSearch.Util;
using AggPanSearch.Util.Model;
using AggPanSearch.Entity;
using AggPanSearch.Model;
using AggPanSearch.Web.Controllers;
using AggPanSearch.Entity.PanManage;
using AggPanSearch.Business.PanManage;
using AggPanSearch.Model.Param.PanManage;
using AggPanSearch.Service.PanManage;

namespace AggPanSearch.Web.Areas.PanManage.Controllers
{
    /// <summary>
    /// 创 建：admin
    /// 日 期：2026-11-04 03:11
    /// 描 述：控制器类
    /// </summary>
    [Area("PanManage")]
    public class PanSourceController :  BaseController
    {
        private PanSourceBLL panSourceBLL = new PanSourceBLL();
        private PanSourceAiBLL panSourceAiBLL = new PanSourceAiBLL();

        #region 视图功能
        [AuthorizeFilter("pan:pansource:view")]
        public ActionResult PanSourceIndex()
        {
            return View();
        }

        public ActionResult PanSourceForm()
        {
            return View();
        }

        /// <summary>资源介绍独立弹窗（含读链接、AI 改写）</summary>
        public ActionResult PanSourceIntroForm()
        {
            return View();
        }

        /// <summary>资源图片生成弹窗（图片生成模式 + 弹窗内暂存/保存）</summary>
        public ActionResult PanSourceImageForm()
        {
            return View();
        }
        #endregion

        #region 获取数据
        [HttpGet]
        [AuthorizeFilter("pan:pansource:search")]
        public async Task<ActionResult> GetListJson(PanSourceListParam param)
        {
            TData<List<PanSourceEntity>> obj = await panSourceBLL.GetList(param);
            return Json(obj);
        }

        [HttpGet]
        [AuthorizeFilter("pan:pansource:search")]
        public async Task<ActionResult> GetPageListJson(PanSourceListParam param, Pagination pagination)
        {
            TData<List<PanSourceEntity>> obj = await panSourceBLL.GetPageList(param, pagination);
            return Json(obj);
        }

        [HttpGet]
        public async Task<ActionResult> GetFormJson(long id)
        {
            TData<PanSourceEntity> obj = await panSourceBLL.GetEntity(id);
            return Json(obj);
        }

        /// <summary>
        /// 仅读取夸克分享链接的事实清单（不使用 AI、不消耗 token）。
        /// </summary>
        [HttpGet]
        [AuthorizeFilter("pan:pansource:edit")]
        public async Task<ActionResult> GetShareFactJson(long id, string code)
        {
            TData<ShareFact> obj = await panSourceAiBLL.BuildFact(id, code);
            return Json(obj);
        }

        /// <summary>
        /// 基于链接事实调用 AI 生成资源介绍，只返回文本，不落库。
        /// </summary>
        [HttpGet]
        [AuthorizeFilter("pan:pansource:edit")]
        public async Task<ActionResult> AiRewriteIntroJson(long id, string code)
        {
            TData<AiRewriteResult> obj = await panSourceAiBLL.Rewrite(id, code);
            return Json(obj);
        }
        #endregion

        #region 提交数据
        [HttpPost]
        [AuthorizeFilter("pan:pansource:add,pan:pansource:edit")]
        public async Task<ActionResult> SaveFormJson(PanSourceEntity entity)
        {
            TData<string> obj = await panSourceBLL.SaveForm(entity);
            return Json(obj);
        }

        [HttpPost]
        [AuthorizeFilter("pan:pansource:delete")]
        public async Task<ActionResult> DeleteFormJson(string ids)
        {
            TData obj = await panSourceBLL.DeleteForm(ids);
            return Json(obj);
        }

        /// <summary>
        /// 「本地资源」导出（POST /PanManage/PanSource/ExportTableJson）。
        /// 复用前台「一键导出资源表格」的同一套生成器（ResourceTableExcelBuilder / ResourceTableMarkdownBuilder），
        /// 读取本地资源表（pan_source）按当前筛选（关键词 + 资源分类）导出：
        /// - xlsx：每个资源分类一个工作表（Sheet）的工作簿，列为「资源名称、分享链接」；
        /// - md：一个总 md（所有分类资源汇总）+ 每个有资源的分类一个 md 文件组成 zip 包，列为「资源名称、分享链接、文件大小、资源图片、资源介绍」。
        /// 失败返回 JSON {success,msg}，不泄露内部细节。
        /// </summary>
        [HttpPost]
        [AuthorizeFilter("pan:pansource:search")]
        public async Task<ActionResult> ExportTableJson(string keyword, long? source_category_id, string format)
        {
            keyword = (keyword ?? "").Trim();
            format = (format ?? "").Trim().ToLowerInvariant();
            if (format != "md") format = "xlsx";

            // 分类筛选与页面侧栏口径一致：''/null 全部、0 未分类、具体分类 Id。
            // pan_source.SourceCategoryId 为 int 列，雪花 ID 超出 int 范围时不可能有归属资源，直接导出空。
            int? categoryId = null;
            if (source_category_id.HasValue)
            {
                long v = source_category_id.Value;
                if (v == 0) categoryId = 0;
                else if (v > 0 && v <= int.MaxValue) categoryId = (int)v;
                else return Json(new { success = false, msg = "没有可导出的资源数据" });
            }

            List<PanSourceEntity> items;
            try
            {
                TData<List<PanSourceEntity>> obj = await panSourceBLL.GetList(new PanSourceListParam
                {
                    keyword = keyword,
                    source_category_id = categoryId
                });
                items = obj == null || obj.Tag != 1 || obj.Data == null
                    ? new List<PanSourceEntity>()
                    : obj.Data;
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                return Json(new { success = false, msg = "查询资源失败，请稍后重试" });
            }
            if (items.Count == 0)
            {
                return Json(new { success = false, msg = "没有可导出的资源数据，请调整筛选条件后重试" });
            }

            // 网站网址（pan_conf.web_address）：图片相对路径拼成完整地址；未配置时保留原路径，不影响导出
            string webAddress = await GetWebAddress();

            // 分类名称映射（读取失败不影响导出，分类名缺失的资源归入「未分类」）
            var categoryNameMap = await GetCategoryNameMap();

            // 按分类分组：未绑定分类（null/0/名称缺失）归入「未分类」，固定在最后
            const string unclassified = "未分类";
            var sheetsByName = new Dictionary<string, ResourceTableExcelBuilder.Sheet>(StringComparer.Ordinal);
            var sheetOrder = new List<string>();
            foreach (var item in items.OrderByDescending(t => t.BaseCreateTime ?? DateTime.MinValue))
            {
                string catName = string.Empty;
                if (item.SourceCategoryId.HasValue && item.SourceCategoryId.Value > 0
                    && categoryNameMap.TryGetValue(item.SourceCategoryId.Value, out string resolvedCat))
                {
                    catName = resolvedCat;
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

            if (format == "md")
            {
                // Markdown 导出（含 HTML 飞书文件夹）：列：资源名称、分享链接、文件大小、资源图片、资源介绍
                byte[] mdZipBytes;
                try
                {
                    mdZipBytes = ResourceTableExportHelper.BuildMarkdownZip(sheets,
                        new List<string> { "title", "url", "size", "image", "intro" });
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
                return File(mdZipBytes, "application/zip", ResourceTableExportHelper.SanitizeFileName("本地资源", "本地资源") + ".zip");
            }

            // Excel 列：资源名称、分享链接
            byte[] bytes;
            try
            {
                bytes = ResourceTableExcelBuilder.BuildXlsx(sheets, new List<string> { "title", "url" });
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
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "本地资源.xlsx");
        }

        /// <summary>
        /// 「本地资源」下载静态资源站点（POST /PanManage/PanSource/DownloadStaticSiteZip）。
        /// 数据源：pan_source 启用资源（Status=1 且非软删除），站点内容与前端「静态站点示例」一致
        /// （单页 + 分类锚点 + 站内搜索），生成 index.html + assets/site.css 组成 ZIP 压缩包下载，
        /// 解压后可直接部署为静态站点。无可用资源时返回 JSON {success,msg}。
        /// </summary>
        [HttpPost]
        [AuthorizeFilter("pan:pansource:search")]
        public async Task<ActionResult> DownloadStaticSiteZip()
        {
            byte[] zipBytes;
            try
            {
                zipBytes = await StaticSiteGenerator.GenerateDownloadZipAsync(null);
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                return Json(new { success = false, msg = "静态资源站点生成失败，请稍后重试" });
            }
            if (zipBytes == null || zipBytes.Length == 0)
            {
                return Json(new { success = false, msg = "没有可导出的资源数据，请先添加启用状态的本地资源" });
            }
            return File(zipBytes, "application/zip", "静态资源站点.zip");
        }

        /// <summary>读取网站网址配置（pan_conf.web_address），失败返回空串。</summary>
        private async Task<string> GetWebAddress()
        {
            try
            {
                var confList = await new PanConfService().GetList(new PanConfListParam { ConfKey = "web_address" });
                var confRow = confList?.FirstOrDefault(t => string.Equals(t.ConfKey?.Trim(), "web_address", StringComparison.OrdinalIgnoreCase));
                return confRow?.ConfValue?.Trim() ?? string.Empty;
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                return string.Empty;
            }
        }

        /// <summary>读取资源分类 Id→名称 映射（Id 为雪花 bigint），失败返回空字典。</summary>
        private async Task<Dictionary<long, string>> GetCategoryNameMap()
        {
            var map = new Dictionary<long, string>();
            try
            {
                var catObj = await new PanSourceCategoryBLL().GetList(new PanSourceCategoryListParam());
                if (catObj != null && catObj.Data != null)
                {
                    foreach (var c in catObj.Data)
                    {
                        if (c == null || c.Id == null || c.Id.Value <= 0) continue;
                        string catName = (c.Name ?? string.Empty).Trim();
                        if (catName.Length > 0 && !map.ContainsKey(c.Id.Value))
                        {
                            map[c.Id.Value] = catName;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
            }
            return map;
        }

        /// <summary>把本地资源记录映射为导出表格的一行（字段口径与前台「一键导出资源表格」一致）</summary>
        private static ResourceTableExcelBuilder.Row MapTableRow(PanSourceEntity item, string webAddress)
        {
            return new ResourceTableExcelBuilder.Row
            {
                Title = (item.Title ?? string.Empty).Trim(),
                PanType = ResourceTableExportHelper.PanTypeName(item.IsType),
                Url = (item.Url ?? string.Empty).Trim(),
                Code = (item.Code ?? string.Empty).Trim(),
                FileSize = ResourceTableExportHelper.FormatTableSize(item.FileSize),
                FileCount = item.FileCount.HasValue && item.FileCount.Value > 0 ? item.FileCount.Value.ToString() : string.Empty,
                Validity = (item.ShareValidityPeriod ?? string.Empty).Trim(),
                Image = ResourceTableExportHelper.FirstTableImage(item.VodPic, webAddress),
                Intro = ResourceTableExportHelper.CleanTableIntro(item.VodContent),
            };
        }
        #endregion

        #region 自动截图
        /// <summary>
        /// 启动截图任务：对选中的夸克资源用无头浏览器截图，图片落盘后追加到 vod_pic 末尾。
        /// 后台执行，返回 jobId，前端通过 GetScreenshotProgressJson 轮询进度。
        /// mode 为图片生成模式（1=打开文件夹显示文件列表截图，预留扩展）；persist 为 true 时直接写库，
        /// 为 false（资源图片生成弹窗）时仅落盘并在任务状态中回传图片地址，不写库，由弹窗统一保存。
        /// </summary>
        [HttpPost]
        [AuthorizeFilter("pan:pansource:edit")]
        public ActionResult StartScreenshotJson(string ids, int mode = 1, bool persist = true)
        {
            TData<string> obj = panSourceBLL.StartScreenshot(ids, mode, persist);
            return Json(obj);
        }

        /// <summary>查询截图任务进度；jobId 为空或已过期时返回最近运行中的任务。</summary>
        [HttpGet]
        [AuthorizeFilter("pan:pansource:edit")]
        public ActionResult GetScreenshotProgressJson(string jobId)
        {
            TData<PanSourceScreenshotJobState> obj = panSourceBLL.GetScreenshotProgress(jobId);
            return Json(obj);
        }

        /// <summary>取消正在运行的截图任务（已保存的截图保留）。</summary>
        [HttpPost]
        [AuthorizeFilter("pan:pansource:edit")]
        public ActionResult CancelScreenshotJson(string jobId)
        {
            TData obj = panSourceBLL.CancelScreenshot(jobId);
            return Json(obj);
        }
        #endregion
    }
}
