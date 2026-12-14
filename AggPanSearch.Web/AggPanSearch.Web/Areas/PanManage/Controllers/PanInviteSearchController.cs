using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using AggPanSearch.Util.Model;
using AggPanSearch.Web.Controllers;
using AggPanSearch.Entity.PanManage;
using AggPanSearch.Business.PanManage;
using AggPanSearch.Model.Param.PanManage;
using AggPanSearch.Service.PanManage;

namespace AggPanSearch.Web.Areas.PanManage.Controllers
{
    /// <summary>
    /// 描 述："我的下级"控制器（pan_invitesearch 查询记录 + 后续的下级展示）
    /// </summary>
    [Area("PanManage")]
    public class PanInviteSearchController : BaseController
    {
        private PanInviteSearchBLL panInviteSearchBLL = new PanInviteSearchBLL();
        private PanInviteSuccessBLL panInviteSuccessBLL = new PanInviteSuccessBLL();
        private PanSourceShareBLL panSourceShareBLL = new PanSourceShareBLL();
        private PanInviteStatsBLL panInviteStatsBLL = new PanInviteStatsBLL();

        #region 视图功能

        /// <summary>
        /// "我的下级"页面：含"我的下级 / 查询记录"两个 Tab。菜单由用户后台自行添加（本功能不强校验权限码，仅需登录）
        /// </summary>
        [AuthorizeFilter]
        public ActionResult PanInviteSearchIndex()
        {
            return View();
        }

        #endregion

        #region 获取数据

        [HttpGet]
        [AuthorizeFilter]
        public async Task<ActionResult> GetPageListJson(PanInviteSearchListParam param, Pagination pagination)
        {
            TData<List<PanInviteSearchEntity>> obj = await panInviteSearchBLL.GetPageList(param, pagination);
            return Json(obj);
        }

        /// <summary>
        /// 获取"我的下级"成员明细分页（pan_invitesuccess）
        /// </summary>
        [HttpGet]
        [AuthorizeFilter]
        public async Task<ActionResult> GetSuccessPageListJson(PanInviteSuccessListParam param, Pagination pagination)
        {
            TData<List<PanInviteSuccessEntity>> obj = await panInviteSuccessBLL.GetPageList(param, pagination);
            return Json(obj);
        }

        /// <summary>
        /// 获取"下级分享转存"分页（pan_source_share）
        /// </summary>
        [HttpGet]
        [AuthorizeFilter]
        public async Task<ActionResult> GetSourceSharePageListJson(PanSourceShareListParam param, Pagination pagination)
        {
            TData<List<PanSourceShareEntity>> obj = await panSourceShareBLL.GetPageList(param, pagination);
            return Json(obj);
        }

        /// <summary>
        /// 获取"我的下级"页统计数据（邀请人数 / 上传Cookie人数 / 转存分享数量：今日、昨日、本周、总计）
        /// </summary>
        [HttpGet]
        [AuthorizeFilter]
        public async Task<ActionResult> GetStatsJson()
        {
            TData<PanInviteStatsSnapshot> obj = await panInviteStatsBLL.GetStats();
            return Json(obj);
        }

        #endregion

        #region 提交数据

        /// <summary>
        /// 删除选中的查询记录
        /// </summary>
        [HttpPost]
        [AuthorizeFilter]
        public async Task<ActionResult> DeleteFormJson(string ids)
        {
            TData obj = await panInviteSearchBLL.DeleteForm(ids);
            return Json(obj);
        }

        /// <summary>
        /// 清空查询记录（truncate，不可恢复）
        /// </summary>
        [HttpPost]
        [AuthorizeFilter]
        public async Task<ActionResult> ClearFormJson()
        {
            TData obj = await panInviteSearchBLL.ClearForm();
            return Json(obj);
        }

        /// <summary>
        /// 删除选中的成员明细（pan_invitesuccess）
        /// </summary>
        [HttpPost]
        [AuthorizeFilter]
        public async Task<ActionResult> DeleteSuccessFormJson(string ids)
        {
            TData obj = await panInviteSuccessBLL.DeleteForm(ids);
            return Json(obj);
        }

        /// <summary>
        /// 删除选中的转存分享记录（pan_source_share）
        /// </summary>
        [HttpPost]
        [AuthorizeFilter]
        public async Task<ActionResult> DeleteSourceShareFormJson(string ids)
        {
            TData obj = await panSourceShareBLL.DeleteForm(ids);
            return Json(obj);
        }

        /// <summary>
        /// 清空全部转存分享记录（truncate，不可恢复）
        /// </summary>
        [HttpPost]
        [AuthorizeFilter]
        public async Task<ActionResult> ClearSourceShareFormJson()
        {
            TData obj = await panSourceShareBLL.ClearForm();
            return Json(obj);
        }

        #endregion
    }
}