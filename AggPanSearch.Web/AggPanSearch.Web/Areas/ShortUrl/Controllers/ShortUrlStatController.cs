using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using AggPanSearch.Util.Model;
using AggPanSearch.Web.Controllers;
using AggPanSearch.Entity.PanManage;
using AggPanSearch.Business.PanManage;
using AggPanSearch.Model.Param.PanManage;

namespace AggPanSearch.Web.Areas.ShortUrl.Controllers
{
    /// <summary>
    /// 描 述：短链接每日浏览统计控制器（pan_shorturl_viewstat）
    /// </summary>
    [Area("ShortUrl")]
    public class ShortUrlStatController : BaseController
    {
        private PanShortUrlViewStatBLL panShortUrlViewStatBLL = new PanShortUrlViewStatBLL();

        #region 视图功能

        [AuthorizeFilter("shorturl:shorturlstat:view")]
        public ActionResult ShortUrlStatIndex()
        {
            return View();
        }

        #endregion

        #region 获取数据

        [HttpGet]
        [AuthorizeFilter("shorturl:shorturlstat:search")]
        public async Task<ActionResult> GetPageListJson(PanShortUrlViewStatListParam param, Pagination pagination)
        {
            TData<List<PanShortUrlViewStatEntity>> obj = await panShortUrlViewStatBLL.GetPageList(param, pagination);
            return Json(obj);
        }

        /// <summary>转换记录维度统计分页（一条短链转换记录一行，按统计日期区间合计）。</summary>
        [HttpGet]
        [AuthorizeFilter("shorturl:shorturlstat:search")]
        public async Task<ActionResult> GetRecordPageListJson(PanShortUrlViewStatListParam param, Pagination pagination)
        {
            TData<List<PanShortUrlViewStatSummaryEntity>> obj = await panShortUrlViewStatBLL.GetRecordPageList(param, pagination);
            return Json(obj);
        }

        /// <summary>某个短码的每日明细（统计列表展开行）。</summary>
        [HttpGet]
        [AuthorizeFilter("shorturl:shorturlstat:search")]
        public async Task<ActionResult> GetDailyListJson(PanShortUrlViewStatListParam param)
        {
            TData<List<PanShortUrlViewStatEntity>> obj = await panShortUrlViewStatBLL.GetDailyList(param);
            return Json(obj);
        }

        #endregion
    }
}
