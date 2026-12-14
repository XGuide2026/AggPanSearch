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
    /// 描 述：下级分享转存记录业务逻辑（pan_source_share）
    /// </summary>
    public class PanSourceShareBLL
    {
        private PanSourceShareService panSourceShareService = new PanSourceShareService();

        #region 获取数据

        /// <summary>
        /// 分页查询转存分享记录（后台"下级分享转存"页签使用）
        /// </summary>
        public async Task<TData<List<PanSourceShareEntity>>> GetPageList(PanSourceShareListParam param, Pagination pagination)
        {
            TData<List<PanSourceShareEntity>> obj = new TData<List<PanSourceShareEntity>>();
            obj.Data = await panSourceShareService.GetPageList(param, pagination);
            obj.Total = pagination.TotalCount;
            obj.Tag = 1;
            return obj;
        }

        /// <summary>
        /// 分页查询某用户的转存分享记录（按手机号）
        /// </summary>
        public async Task<TData<List<PanSourceShareEntity>>> GetPageListByMobile(string mobile, int pageIndex, int pageSize)
        {
            return await panSourceShareService.GetPageListByMobile(mobile, pageIndex, pageSize);
        }

        #endregion

        #region 提交数据

        /// <summary>
        /// 删除选中的转存分享记录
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
            await panSourceShareService.DeleteForm(idArr);
            obj.Tag = 1;
            return obj;
        }

        /// <summary>
        /// 清空全部转存分享记录
        /// </summary>
        public async Task<TData> ClearForm()
        {
            TData obj = new TData();
            await panSourceShareService.ClearForm();
            obj.Tag = 1;
            return obj;
        }

        #endregion
    }
}