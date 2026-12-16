using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using AggPanSearch.PanTool.Quark;
using AggPanSearch.Util;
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

        /// <summary>
        /// 查看指定记录解密后的网盘 Cookie 明文（仅后台授权用户可见，用于核对 / 复制）
        /// 返回 Data.Cookie=Cookie 明文，另外附带 Mobile / PanType 便于弹窗展示上下文
        /// </summary>
        [HttpGet]
        [AuthorizeFilter]
        public async Task<ActionResult> GetCookieJson(long id)
        {
            TData<Dictionary<string, string>> obj = new TData<Dictionary<string, string>>();
            Dictionary<string, string> data = new Dictionary<string, string>();
            try
            {
                TData<PanInviteExportEntity> entityObj = await panInviteExportBLL.GetEntity(id);
                if (entityObj.Tag != 1 || entityObj.Data == null)
                {
                    obj.Tag = 0;
                    obj.Message = "记录不存在或已被删除";
                    return Json(obj);
                }

                PanInviteExportEntity record = entityObj.Data;
                string cookie;
                try
                {
                    cookie = SecurityHelper.AESDecryptFromBase64(record.Cookie ?? string.Empty);
                }
                catch (Exception ex)
                {
                    obj.Tag = 0;
                    obj.Message = "网盘 Cookie 解密失败：" + ex.Message;
                    return Json(obj);
                }

                if (string.IsNullOrWhiteSpace(cookie))
                {
                    obj.Tag = 0;
                    obj.Message = "网盘 Cookie 为空，请重新上传";
                    return Json(obj);
                }

                data["Cookie"] = cookie;
                data["Mobile"] = record.Mobile ?? string.Empty;
                data["PanType"] = record.PanType ?? string.Empty;
                obj.Tag = 1;
                obj.Data = data;
            }
            catch (Exception ex)
            {
                obj.Tag = 0;
                obj.Message = "获取网盘 Cookie 失败：" + ex.Message;
            }
            return Json(obj);
        }

        #endregion

        #region 提交数据

        /// <summary>
        /// 检测指定记录的网盘 Cookie 是否有效：
        /// 用记录中加密存储的 Cookie 实际调用夸克 config 接口校验登录态。
        /// 返回 Valid=1 有效 / Valid=0 无效，Message 为可直接展示的中文说明（有效时附账号信息摘要）；
        /// 不落库、不回传 Cookie 明文。单次最长约 60 秒，前端需放宽超时与等待提示。
        /// </summary>
        [HttpPost]
        [AuthorizeFilter]
        public async Task<ActionResult> CheckCookieJson(long id)
        {
            TData<Dictionary<string, string>> obj = new TData<Dictionary<string, string>>();
            Dictionary<string, string> data = new Dictionary<string, string>();
            try
            {
                TData<PanInviteExportEntity> entityObj = await panInviteExportBLL.GetEntity(id);
                if (entityObj.Tag != 1 || entityObj.Data == null)
                {
                    obj.Tag = 0;
                    obj.Message = "记录不存在或已被删除";
                    return Json(obj);
                }

                PanInviteExportEntity record = entityObj.Data;
                // 当前表只收录夸克 Cookie（前台"上传网盘Cookie"面板可选项随类型清单扩展），
                // 非夸克类型不做检测，避免用错客户端把正常 Cookie 判成失效
                if (!string.IsNullOrWhiteSpace(record.PanType)
                    && record.PanType.IndexOf("夸克", StringComparison.Ordinal) < 0)
                {
                    data["Valid"] = "0";
                    data["Message"] = "暂不支持检测该网盘类型（" + record.PanType.Trim() + "）";
                    obj.Tag = 1;
                    obj.Data = data;
                    return Json(obj);
                }

                string cookie;
                try
                {
                    cookie = SecurityHelper.AESDecryptFromBase64(record.Cookie ?? string.Empty);
                }
                catch (Exception ex)
                {
                    data["Valid"] = "0";
                    data["Message"] = "网盘 Cookie 解密失败，请重新上传：" + ex.Message;
                    obj.Tag = 1;
                    obj.Data = data;
                    return Json(obj);
                }

                if (string.IsNullOrWhiteSpace(cookie))
                {
                    data["Valid"] = "0";
                    data["Message"] = "网盘 Cookie 为空，请重新上传";
                    obj.Tag = 1;
                    obj.Data = data;
                    return Json(obj);
                }

                string summary = await new QuarkPanClient(cookie).CheckCookieAsync(default).ConfigureAwait(false);
                data["Valid"] = "1";
                data["Message"] = "网盘 Cookie 有效（" + summary + "）";
                obj.Tag = 1;
                obj.Data = data;
            }
            catch (QuarkPanException ex)
            {
                // Cookie 失效属于正常业务结果，用 Tag=1 + Valid=0 返回，避免前端当作系统异常
                data["Valid"] = "0";
                data["Message"] = "网盘 Cookie 无效：" + ex.Message;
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
