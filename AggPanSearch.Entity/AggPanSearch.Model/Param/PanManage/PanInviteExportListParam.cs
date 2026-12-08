using System;

namespace AggPanSearch.Model.Param.PanManage
{
    /// <summary>
    /// 描 述：下级网盘Cookie（资源导出记录）查询参数
    /// </summary>
    public class PanInviteExportListParam
    {
        /// <summary>
        /// 名称（模糊匹配，对应 Mobile 列）
        /// </summary>
        public string keyword { get; set; }

        /// <summary>
        /// 网盘类型（中文名，精确匹配）
        /// </summary>
        public string panType { get; set; }

        /// <summary>
        /// 是否导出静态站点：1=是，0=否，-1/空=全部
        /// </summary>
        public int? is_export_site { get; set; }

        /// <summary>
        /// 是否导出资源表格：1=是，0=否，-1/空=全部
        /// </summary>
        public int? is_export_table { get; set; }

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
