using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using AggPanSearch.Util.Model;
using AggPanSearch.Web.Controllers;
using AggPanSearch.Entity.PanManage;
using AggPanSearch.Business.PanManage;
using AggPanSearch.Model.Param.PanManage;

namespace AggPanSearch.Web.Areas.PanManage.Controllers
{
    /// <summary>
    /// 描 述："下级网盘Cookie"控制器（pan_invitecookie 下级上传网盘Cookie后的资源导出记录）
    /// 仅提供数据接口，页面由"我的下级"（PanInviteSearch）页面的页签承载
    /// </summary>
    [Area("PanManage")]
    public class PanInviteExportController : BaseController
    {
        private PanInviteExportBLL panInviteExportBLL = new PanInviteExportBLL();

        #region 获取数据

        /// <summary>
        /// 分页查询下级网盘Cookie记录
        /// </summary>
        [HttpGet]
        [AuthorizeFilter]
        public async Task<ActionResult> GetPageListJson(PanInviteExportListParam param, Pagination pagination)
        {
            TData<List<PanInviteExportEntity>> obj = await panInviteExportBLL.GetPageList(param, pagination);
            return Json(obj);
        }

        #endregion

        #region 提交数据

        /// <summary>
        /// 删除选中的记录
        /// </summary>
        [HttpPost]
        [AuthorizeFilter]
        public async Task<ActionResult> DeleteFormJson(string ids)
        {
            TData obj = await panInviteExportBLL.DeleteForm(ids);
            return Json(obj);
        }

        /// <summary>
        /// 清空记录（truncate，不可恢复）
        /// </summary>
        [HttpPost]
        [AuthorizeFilter]
        public async Task<ActionResult> ClearFormJson()
        {
            TData obj = await panInviteExportBLL.ClearForm();
            return Json(obj);
        }

        #endregion
    }
}
