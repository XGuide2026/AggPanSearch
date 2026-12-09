using System;

namespace AggPanSearch.Model.Param.PanManage
{
    /// <summary>
    /// 描 述：下级分享转存记录查询参数
    /// </summary>
    public class PanSourceShareListParam
    {
        /// <summary>
        /// 手机号（模糊匹配）
        /// </summary>
        public string keyword { get; set; }

        /// <summary>
        /// 网盘类型：0夸克网盘 1阿里网盘 …（空=全部）
        /// </summary>
        public int? is_type { get; set; }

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