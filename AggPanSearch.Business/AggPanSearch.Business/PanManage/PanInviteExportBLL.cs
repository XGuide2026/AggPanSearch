using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AggPanSearch.Entity.PanManage;
using AggPanSearch.Model.Param.PanManage;
using AggPanSearch.Service.PanManage;
using AggPanSearch.Util;
using AggPanSearch.Util.Model;

namespace AggPanSearch.Business.PanManage
{
    /// <summary>
    /// 描 述：下级上传网盘 Cookie 的资源导出记录业务逻辑（pan_invitecookie，原表名 pan_inviteexport）
    /// </summary>
    public class PanInviteExportBLL
    {
        private PanInviteExportService panInviteExportService = new PanInviteExportService();

        #region 获取数据

        /// <summary>
        /// 分页查询下级网盘Cookie记录（后台"下级网盘Cookie"页签使用）
        /// </summary>
        public async Task<TData<List<PanInviteExportEntity>>> GetPageList(PanInviteExportListParam param, Pagination pagination)
        {
            TData<List<PanInviteExportEntity>> obj = new TData<List<PanInviteExportEntity>>();
            obj.Data = await panInviteExportService.GetPageList(param, pagination);
            obj.Total = pagination.TotalCount;
            obj.Tag = 1;
            return obj;
        }

        /// <summary>
        /// 按用户标识（Mobile 列）查询该用户已提交的网盘Cookie记录（前台"一键搭建静态资源站点"下拉框使用）
        /// </summary>
        public async Task<TData<List<PanInviteExportEntity>>> GetListByMobile(string mobile, int topCount)
        {
            TData<List<PanInviteExportEntity>> obj = new TData<List<PanInviteExportEntity>>();
            obj.Data = await panInviteExportService.GetListByMobile(mobile, topCount);
            obj.Tag = 1;
            return obj;
        }

        public async Task<TData<PanInviteExportEntity>> GetEntity(long id)
        {
            TData<PanInviteExportEntity> obj = new TData<PanInviteExportEntity>();
            obj.Data = await panInviteExportService.GetEntity(id);
            if (obj.Data == null)
            {
                obj.Message = "请求失败，记录不存在";
            }
            else
            {
                obj.Tag = 1;
            }
            return obj;
        }

        #endregion

        #region 提交数据

        /// <summary>
        /// 写入一条资源导出记录（前台"上传网盘Cookie"面板调用）
        /// </summary>
        /// <param name="name">用户自定义名称（存入 Name 列，可为空）</param>
        /// <param name="mobile">用户手机号（存入 Mobile 列，作为该记录的用户标识）</param>
        /// <param name="cookie">网盘 Cookie 明文（内部加密后存储）</param>
        /// <param name="panType">网盘类型（中文名）</param>
        /// <param name="isExportSite">是否导出静态站点</param>
        /// <param name="isExportTable">是否导出资源表格</param>
        /// <param name="ip">来源IP</param>
        public async Task<TData> AddExport(string name, string mobile, string cookie, string panType, bool isExportSite, bool isExportTable, string ip)
        {
            TData obj = new TData();
            try
            {
                await panInviteExportService.AddExport(name, mobile, cookie, panType, isExportSite, isExportTable, ip);
                obj.Tag = 1;
                obj.Message = "上传成功";
            }
            catch (Exception ex)
            {
                obj.Tag = 0;
                obj.Message = ex.Message;
            }
            return obj;
        }

        /// <summary>
        /// 删除选中的记录
        /// </summary>
        public async Task<TData> DeleteForm(string ids)
        {
            TData obj = new TData();
            if (string.IsNullOrWhiteSpace(ids))
            {
                obj.Message = "参数错误，未选择要删除的记录";
                return obj;
            }
            long[] idArr = TextHelper.SplitToArray<long>(ids, ',');
            if (idArr.Length == 0)
            {
                obj.Message = "参数错误，未选择要删除的记录";
                return obj;
            }
            await panInviteExportService.DeleteForm(idArr);
            obj.Tag = 1;
            return obj;
        }

        /// <summary>
        /// 清空记录
        /// </summary>
        public async Task<TData> ClearForm()
        {
            TData obj = new TData();
            await panInviteExportService.ClearForm();
            obj.Tag = 1;
            return obj;
        }

        /// <summary>
        /// 标记「已导出静态站点」：置 IsExportSite=1 并回写导出时间。
        /// 前台「一键搭建静态资源站点」生成成功回调。
        /// </summary>
        public async Task<TData> MarkExportSite(long id, DateTime time)
        {
            TData obj = new TData();
            try
            {
                await panInviteExportService.MarkExportSite(id, time);
                obj.Tag = 1;
            }
            catch (Exception ex)
            {
                obj.Tag = 0;
                obj.Message = ex.Message;
            }
            return obj;
        }

        /// <summary>
        /// 标记「已导出资源表格」：置 IsExportTable=1 并回写导出时间。
        /// 前台「一键导出资源表格」成功回调。
        /// </summary>
        public async Task<TData> MarkExportTable(long id, DateTime time)
        {
            TData obj = new TData();
            try
            {
                await panInviteExportService.MarkExportTable(id, time);
                obj.Tag = 1;
            }
            catch (Exception ex)
            {
                obj.Tag = 0;
                obj.Message = ex.Message;
            }
            return obj;
        }

        #endregion
    }
}