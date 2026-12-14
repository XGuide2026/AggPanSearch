using System.Threading.Tasks;
using AggPanSearch.Service.PanManage;
using AggPanSearch.Util.Model;

namespace AggPanSearch.Business.PanManage
{
    /// <summary>
    /// 描 述："我的下级"页统计数据业务逻辑（邀请人数 / 上传Cookie人数 / 转存分享数量）
    /// </summary>
    public class PanInviteStatsBLL
    {
        private PanInviteStatsService panInviteStatsService = new PanInviteStatsService();

        /// <summary>
        /// 获取"我的下级"页三组统计数据（今日 / 昨日 / 本周 / 总计）
        /// </summary>
        public async Task<TData<PanInviteStatsSnapshot>> GetStats()
        {
            TData<PanInviteStatsSnapshot> obj = new TData<PanInviteStatsSnapshot>();
            obj.Data = await panInviteStatsService.GetStatsAsync();
            obj.Tag = 1;
            return obj;
        }
    }
}