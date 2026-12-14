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
    /// 描 述：邀请搜索记录业务逻辑（pan_invitesearch）
    /// </summary>
    public class PanInviteSearchBLL
    {
        private PanInviteSearchService panInviteSearchService = new PanInviteSearchService();

        #region 获取数据

        public async Task<TData<List<PanInviteSearchEntity>>> GetList(PanInviteSearchListParam param)
        {
            TData<List<PanInviteSearchEntity>> obj = new TData<List<PanInviteSearchEntity>>();
            obj.Data = await panInviteSearchService.GetList(param);
            obj.Total = obj.Data.Count;
            obj.Tag = 1;
            return obj;
        }

        public async Task<TData<List<PanInviteSearchEntity>>> GetPageList(PanInviteSearchListParam param, Pagination pagination)
        {
            TData<List<PanInviteSearchEntity>> obj = new TData<List<PanInviteSearchEntity>>();
            obj.Data = await panInviteSearchService.GetPageList(param, pagination);
            obj.Total = pagination.TotalCount;
            obj.Tag = 1;
            return obj;
        }

        public async Task<TData<PanInviteSearchEntity>> GetEntity(long id)
        {
            TData<PanInviteSearchEntity> obj = new TData<PanInviteSearchEntity>();
            obj.Data = await panInviteSearchService.GetEntity(id);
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
        /// 写入一条邀请搜索记录（前台查询接口调用，失败不影响查询本身）
        /// </summary>
        public async Task<TData> AddRecord(string keywords, string ip, bool isInvite, int memberCount, string msg, string dataJson)
        {
            TData obj = new TData();
            try
            {
                await panInviteSearchService.AddRecord(keywords, ip, isInvite, memberCount, msg, dataJson);
                obj.Tag = 1;
            }
            catch (Exception ex)
            {
                obj.Tag = 0;
                obj.Message = ex.Message;
            }
            return obj;
        }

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
            await panInviteSearchService.DeleteForm(idArr);
            obj.Tag = 1;
            return obj;
        }

        /// <summary>
        /// 清空查询记录
        /// </summary>
        public async Task<TData> ClearForm()
        {
            TData obj = new TData();
            await panInviteSearchService.ClearForm();
            obj.Tag = 1;
            return obj;
        }

        #endregion
    }
}