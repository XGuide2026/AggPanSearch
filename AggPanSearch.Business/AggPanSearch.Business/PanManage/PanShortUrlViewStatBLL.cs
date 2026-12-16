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
    /// 描 述：短链接每日浏览统计业务逻辑（pan_shorturl_viewstat）
    /// </summary>
    public class PanShortUrlViewStatBLL
    {
        private PanShortUrlViewStatService panShortUrlViewStatService = new PanShortUrlViewStatService();

        #region 获取数据

        public async Task<TData<List<PanShortUrlViewStatEntity>>> GetPageList(PanShortUrlViewStatListParam param, Pagination pagination)
        {
            TData<List<PanShortUrlViewStatEntity>> obj = new TData<List<PanShortUrlViewStatEntity>>();
            obj.Data = await panShortUrlViewStatService.GetPageList(param, pagination);
            obj.Total = pagination.TotalCount;
            obj.Tag = 1;
            return obj;
        }

        /// <summary>分页查询「转换记录维度」统计：一条短链转换记录一行（统计区间内合计）。</summary>
        public async Task<TData<List<PanShortUrlViewStatSummaryEntity>>> GetRecordPageList(PanShortUrlViewStatListParam param, Pagination pagination)
        {
            TData<List<PanShortUrlViewStatSummaryEntity>> obj = new TData<List<PanShortUrlViewStatSummaryEntity>>();
            obj.Data = await panShortUrlViewStatService.GetRecordPageList(param, pagination);
            obj.Total = pagination.TotalCount;
            obj.Tag = 1;
            return obj;
        }

        /// <summary>查询某个短码的每日明细（统计列表展开行用）。</summary>
        public async Task<TData<List<PanShortUrlViewStatEntity>>> GetDailyList(PanShortUrlViewStatListParam param)
        {
            TData<List<PanShortUrlViewStatEntity>> obj = new TData<List<PanShortUrlViewStatEntity>>();
            bool hasShortKey = param != null && !string.IsNullOrWhiteSpace(param.shortKey);
            bool hasShortUrlId = param != null && param.shortUrlId != null && param.shortUrlId.Value > 0;
            if (!hasShortKey && !hasShortUrlId)
            {
                obj.Message = "参数错误，缺少短链接码";
                return obj;
            }
            if (hasShortKey)
            {
                param.shortKey = param.shortKey.Trim();
            }
            obj.Data = await panShortUrlViewStatService.GetDailyList(param);
            obj.Total = obj.Data.Count;
            obj.Tag = 1;
            return obj;
        }

        #endregion

        #region 提交数据

        /// <summary>当日浏览统计累加（前台跳转命中防刷判定后调用）；失败只记录日志，不影响跳转。</summary>
        public async Task IncreaseViewStat(long shortUrlId, string shortKey, string resourceName, int clientType)
        {
            try
            {
                await panShortUrlViewStatService.IncreaseViewStat(shortUrlId, shortKey, resourceName, DateTime.Today, clientType);
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
            }
        }

        #endregion
    }
}
