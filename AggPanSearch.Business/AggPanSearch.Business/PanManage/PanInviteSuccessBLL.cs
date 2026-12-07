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
    /// 描 述：邀请成功成员明细业务逻辑（pan_invitesuccess）
    /// </summary>
    public class PanInviteSuccessBLL
    {
        private PanInviteSuccessService panInviteSuccessService = new PanInviteSuccessService();

        #region 获取数据

        public async Task<TData<List<PanInviteSuccessEntity>>> GetList(PanInviteSuccessListParam param)
        {
            TData<List<PanInviteSuccessEntity>> obj = new TData<List<PanInviteSuccessEntity>>();
            obj.Data = await panInviteSuccessService.GetList(param);
            obj.Total = obj.Data.Count;
            obj.Tag = 1;
            return obj;
        }

        public async Task<TData<List<PanInviteSuccessEntity>>> GetPageList(PanInviteSuccessListParam param, Pagination pagination)
        {
            TData<List<PanInviteSuccessEntity>> obj = new TData<List<PanInviteSuccessEntity>>();
            obj.Data = await panInviteSuccessService.GetPageList(param, pagination);
            obj.Total = pagination.TotalCount;
            obj.Tag = 1;
            return obj;
        }

        public async Task<TData<PanInviteSuccessEntity>> GetEntity(long id)
        {
            TData<PanInviteSuccessEntity> obj = new TData<PanInviteSuccessEntity>();
            obj.Data = await panInviteSuccessService.GetEntity(id);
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
            await panInviteSuccessService.DeleteForm(idArr);
            obj.Tag = 1;
            return obj;
        }

        #endregion
    }
}