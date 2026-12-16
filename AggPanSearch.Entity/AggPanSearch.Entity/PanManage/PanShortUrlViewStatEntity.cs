using System;
using Newtonsoft.Json;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations.Schema;
using AggPanSearch.Util;

namespace AggPanSearch.Entity.PanManage
{
    /// <summary>
    /// 描 述：短链接每日浏览统计实体（pan_shorturl_viewstat）
    /// </summary>
    [Table("pan_shorturl_viewstat")]
    public class PanShortUrlViewStatEntity : BaseEntity
    {
        /// <summary>短链接转换记录 Id（pan_shorturl.Id）</summary>
        [Description("短链接记录Id")]
        public long? ShortUrlId { get; set; }

        /// <summary>短链接码（即原网盘链接的 share 标识；冗余，统计页按此聚合并检索）</summary>
        [Description("短链接码")]
        public string ShortKey { get; set; }

        /// <summary>资源名称（冗余快照，短链删除后仍可展示）</summary>
        [Description("资源名称")]
        public string ResourceName { get; set; }

        /// <summary>统计日期</summary>
        [JsonConverter(typeof(DateTimeJsonConverter))]
        [Description("统计日期")]
        public DateTime? StatDate { get; set; }

        /// <summary>移动端浏览数量</summary>
        [Description("移动端浏览数量")]
        public int? MobileCount { get; set; }

        /// <summary>电脑端浏览数量</summary>
        [Description("电脑端浏览数量")]
        public int? DesktopCount { get; set; }

        /// <summary>未知客户端浏览数量</summary>
        [Description("未知客户端浏览数量")]
        public int? UnknownCount { get; set; }

        /// <summary>合计浏览数量（三类之和，仅查询返回，不落库）</summary>
        [NotMapped]
        [Description("合计浏览数量")]
        public int? TotalCount { get; set; }

        /// <summary>创建时间</summary>
        [JsonConverter(typeof(DateTimeJsonConverter))]
        [Description("创建时间")]
        public DateTime? CreateTime { get; set; }

        /// <summary>最后更新时间</summary>
        [JsonConverter(typeof(DateTimeJsonConverter))]
        [Description("最后更新时间")]
        public DateTime? ModifyTime { get; set; }
    }
}
