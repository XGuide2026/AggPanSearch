using System;
using System.Data.Common;
using System.Threading.Tasks;
using AggPanSearch.Data;
using AggPanSearch.Data.Repository;
using AggPanSearch.Util;
using Newtonsoft.Json;

namespace AggPanSearch.Service.PanManage
{
    /// <summary>
    /// 单一维度统计项（今日 / 昨日 / 本周 / 总计）
    /// </summary>
    public sealed class PanelStats
    {
        /// <summary>今日数量</summary>
        [JsonProperty("today")]
        public int Today { get; set; }

        /// <summary>昨日数量</summary>
        [JsonProperty("yesterday")]
        public int Yesterday { get; set; }

        /// <summary>本周数量（周一起始）</summary>
        [JsonProperty("week")]
        public int Week { get; set; }

        /// <summary>累计总数量</summary>
        [JsonProperty("total")]
        public int Total { get; set; }
    }

    /// <summary>
    /// "我的下级"页统计快照：邀请人数 / 上传Cookie人数 / 转存分享数量
    /// </summary>
    public sealed class PanInviteStatsSnapshot
    {
        /// <summary>邀请人数数据统计</summary>
        [JsonProperty("invite")]
        public PanelStats Invite { get; set; }

        /// <summary>上传Cookie人数数据统计</summary>
        [JsonProperty("cookie")]
        public PanelStats Cookie { get; set; }

        /// <summary>转存分享数量数据统计</summary>
        [JsonProperty("share")]
        public PanelStats Share { get; set; }
    }

    /// <summary>
    /// 描 述："我的下级"页统计数据服务
    /// 邀请人数：pan_invitesearch 中 IsInvite=1 且按 Keywords 去重的手机号数（同手机号多次查询只算 1 人）
    /// 上传Cookie人数：pan_invitecookie 中按 Mobile 去重的手机号数
    /// 转存分享数量：pan_source_share 中非软删除的记录条数
    /// 时间窗口：今日 [today, today+1)、昨日 [today-1, today)、本周 [本周一 00:00, 下周一 00:00)、总计全量
    /// 后台低频访问，直接 COUNT（时间列走索引），不做缓存。
    /// </summary>
    public class PanInviteStatsService : RepositoryFactory
    {
        /// <summary>邀请人数（指定时间区间，按 Keywords 去重）</summary>
        private const string SqlInvitePeriod =
            "SELECT COUNT(DISTINCT Keywords) FROM pan_invitesearch WHERE IsInvite = 1 AND CreateTime >= @StartTime AND CreateTime < @EndTime";

        /// <summary>邀请人数（累计全量）</summary>
        private const string SqlInviteTotal =
            "SELECT COUNT(DISTINCT Keywords) FROM pan_invitesearch WHERE IsInvite = 1";

        /// <summary>上传Cookie人数（指定时间区间，按 Mobile 去重）</summary>
        private const string SqlCookiePeriod =
            "SELECT COUNT(DISTINCT Mobile) FROM pan_invitecookie WHERE CreateTime >= @StartTime AND CreateTime < @EndTime";

        /// <summary>上传Cookie人数（累计全量）</summary>
        private const string SqlCookieTotal =
            "SELECT COUNT(DISTINCT Mobile) FROM pan_invitecookie";

        /// <summary>转存分享数量（指定时间区间，非软删记录条数）</summary>
        private const string SqlSharePeriod =
            "SELECT COUNT(1) FROM pan_source_share WHERE (IsDelete IS NULL OR IsDelete <> 1) AND BaseCreateTime >= @StartTime AND BaseCreateTime < @EndTime";

        /// <summary>转存分享数量（累计全量）</summary>
        private const string SqlShareTotal =
            "SELECT COUNT(1) FROM pan_source_share WHERE (IsDelete IS NULL OR IsDelete <> 1)";

        /// <summary>
        /// 获取"我的下级"页三组统计数据（一次返回全部 12 个数值）
        /// </summary>
        public async Task<PanInviteStatsSnapshot> GetStatsAsync()
        {
            DateTime today = DateTime.Now.Date;
            // 本周一：周一为一周起始（周日 -> 回退 6 天到上周一）
            DateTime weekStart = today.AddDays(-((int)today.DayOfWeek + 6) % 7);

            // 三组统计串行执行：后台低频访问，避免并发连接数占用，逻辑清晰
            var invite = await CountPanelAsync(SqlInvitePeriod, SqlInviteTotal, today, weekStart);
            var cookie = await CountPanelAsync(SqlCookiePeriod, SqlCookieTotal, today, weekStart);
            var share = await CountPanelAsync(SqlSharePeriod, SqlShareTotal, today, weekStart);

            return new PanInviteStatsSnapshot { Invite = invite, Cookie = cookie, Share = share };
        }

        /// <summary>组装某一组统计（今日/昨日/本周走时间段 SQL，总计走全量 SQL）</summary>
        private async Task<PanelStats> CountPanelAsync(string periodSql, string totalSql, DateTime today, DateTime weekStart)
        {
            return new PanelStats
            {
                Today = await CountAsync(periodSql, today, today.AddDays(1)),
                Yesterday = await CountAsync(periodSql, today.AddDays(-1), today),
                Week = await CountAsync(periodSql, weekStart, weekStart.AddDays(7)),
                Total = await CountAsync(totalSql, null, null)
            };
        }

        /// <summary>执行 COUNT 查询；失败记日志并返回 0，保证接口可正常返回</summary>
        private async Task<int> CountAsync(string sql, DateTime? startTime, DateTime? endTime)
        {
            try
            {
                DbParameter[] parameters = null;
                if (startTime != null && endTime != null)
                {
                    parameters = new[]
                    {
                        DbParameterExtension.CreateDbParameter("@StartTime", startTime.Value),
                        DbParameterExtension.CreateDbParameter("@EndTime", endTime.Value)
                    };
                }
                object obj = await this.BaseRepository().FindObject(sql, parameters);
                return (obj == null || obj == DBNull.Value) ? 0 : Convert.ToInt32(obj);
            }
            catch (Exception ex)
            {
                LogHelper.Error("读取「我的下级」统计失败：" + sql, ex);
                return 0;
            }
        }
    }
}