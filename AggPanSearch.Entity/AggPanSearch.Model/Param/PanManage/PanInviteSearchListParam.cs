using System;

namespace AggPanSearch.Model.Param.PanManage
{
    /// <summary>
    /// 描 述：邀请搜索记录查询参数
    /// </summary>
    public class PanInviteSearchListParam
    {
        /// <summary>
        /// 查询手机号（模糊匹配）
        /// </summary>
        public string keyword { get; set; }

        /// <summary>
        /// 查询来源IP（模糊匹配）
        /// </summary>
        public string ip { get; set; }

        /// <summary>
        /// 是否邀请：1=是，0=否，-1/空=全部
        /// </summary>
        public int? is_invite { get; set; }

        /// <summary>
        /// 开始时间（含当天 00:00:00）
        /// </summary>
        public DateTime? startTime { get; set; }

        /// <summary>
        /// 结束时间（含当天 23:59:59）
        /// </summary>
        public DateTime? endTime { get; set; }
    }
}