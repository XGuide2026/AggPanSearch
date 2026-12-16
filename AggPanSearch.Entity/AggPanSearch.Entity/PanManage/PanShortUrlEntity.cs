using System;
using Newtonsoft.Json;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations.Schema;
using AggPanSearch.Util;

namespace AggPanSearch.Entity.PanManage
{
    /// <summary>
    /// 描 述：短链接转换实体（pan_shorturl）
    /// </summary>
    [Table("pan_shorturl")]
    public class PanShortUrlEntity : BaseEntity
    {
        /// <summary>资源名称</summary>
        [Description("资源名称")]
        public string ResourceName { get; set; }

        /// <summary>原网盘链接（可含 /#/list/share 尾缀）</summary>
        [Description("原网盘链接")]
        public string NetdiskUrl { get; set; }

        /// <summary>短链接码（即原网盘链接的 share 标识，如 967781a4d102；创建后不再变化）</summary>
        [Description("短链接码")]
        public string ShortKey { get; set; }

        /// <summary>完整短链接，裸域名格式不含协议（如 52pansou.com/quark/967781a4d102）</summary>
        [Description("短链接")]
        public string ShortUrl { get; set; }

        /// <summary>是否自动跳转：1=直接跳转到原网盘链接（不显示中转页） 0=先显示中转页，由中转页自动跳转</summary>
        [Description("是否自动跳转")]
        public int? AutoRedirect { get; set; }

        /// <summary>资源文件个数</summary>
        [Description("资源文件个数")]
        public int? FileCount { get; set; }

        /// <summary>资源大小：单位 M（1024 进制，如 6.2G 存为 6349），NULL 表示未填写</summary>
        [Description("资源大小")]
        public int? FileSize { get; set; }

        /// <summary>浏览次数</summary>
        [Description("浏览次数")]
        public int? ViewTimes { get; set; }

        /// <summary>创建时间</summary>
        [JsonConverter(typeof(DateTimeJsonConverter))]
        [Description("创建时间")]
        public DateTime? CreateTime { get; set; }
    }
}