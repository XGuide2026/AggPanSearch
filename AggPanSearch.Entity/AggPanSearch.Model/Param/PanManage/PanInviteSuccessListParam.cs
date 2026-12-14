using System;

namespace AggPanSearch.Model.Param.PanManage
{
    /// <summary>
    /// 描 述：邀请成功成员明细查询参数（后台"我的下级"页面）
    /// </summary>
    public class PanInviteSuccessListParam
    {
        /// <summary>
        /// 查询手机号（模糊匹配）
        /// </summary>
        public string keyword { get; set; }

        /// <summary>
        /// 来源IP（模糊匹配）
        /// </summary>
        public string ip { get; set; }

        /// <summary>
        /// 成员手机号（模糊匹配）
        /// </summary>
        public string phone { get; set; }

        /// <summary>
        /// 是否邀请：1=是，0=否，-1/空=全部
        /// </summary>
        public int? is_invite { get; set; }

        /// <summary>
        /// 开始时间（含当天 00:00:00，按查询时间过滤）
        /// </summary>
        public DateTime? startTime { get; set; }

        /// <summary>
        /// 结束时间（含当天 23:59:59，按查询时间过滤）
        /// </summary>
        public DateTime? endTime { get; set; }
    }
}