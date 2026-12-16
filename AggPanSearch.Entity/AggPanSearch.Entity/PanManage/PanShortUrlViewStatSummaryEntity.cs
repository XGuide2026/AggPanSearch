using System;
using Newtonsoft.Json;
using System.ComponentModel;
using AggPanSearch.Util;

namespace AggPanSearch.Entity.PanManage
{
    /// <summary>
    /// 描 述：短链接浏览统计聚合结果（非数据库表，仅聚合查询返回）
    /// </summary>
    public class PanShortUrlViewStatSummaryEntity : BaseEntity
    {
        /// <summary>短链接码（即原网盘链接的 share 标识，如 967781a4d102）</summary>
        [Description("短链接码")]
        public string ShortKey { get; set; }

        /// <summary>资源名称（统计时的快照）</summary>
        [Description("资源名称")]
        public string ResourceName { get; set; }

        /// <summary>原网盘链接（来自 pan_shorturl，转换记录被删除后为空）</summary>
        [Description("原网盘链接")]
        public string NetdiskUrl { get; set; }

        /// <summary>完整短链接，裸域名格式不含协议（来自 pan_shorturl）</summary>
        [Description("短链接")]
        public string ShortUrl { get; set; }

        /// <summary>移动端浏览数量（区间合计）</summary>
        [Description("移动端浏览数量")]
        public int? MobileCount { get; set; }

        /// <summary>电脑端浏览数量（区间合计）</summary>
        [Description("电脑端浏览数量")]
        public int? DesktopCount { get; set; }

        /// <summary>未知客户端浏览数量（区间合计）</summary>
        [Description("未知客户端浏览数量")]
        public int? UnknownCount { get; set; }

        /// <summary>合计浏览数量（三类之和，仅查询返回，不落库）</summary>
        [Description("合计浏览数量")]
        public int? TotalCount { get; set; }

        /// <summary>有统计数据的自然天数</summary>
        [Description("统计天数")]
        public int? StatDays { get; set; }

        /// <summary>首次统计日期</summary>
        [JsonConverter(typeof(DateTimeJsonConverter))]
        [Description("首次统计日期")]
        public DateTime? FirstStatDate { get; set; }

        /// <summary>最后统计日期</summary>
        [JsonConverter(typeof(DateTimeJsonConverter))]
        [Description("最后统计日期")]
        public DateTime? LastStatDate { get; set; }

        /// <summary>最后更新时间（区间内最新一次计数时间）</summary>
        [JsonConverter(typeof(DateTimeJsonConverter))]
        [Description("最后更新时间")]
        public DateTime? ModifyTime { get; set; }
    }
}
