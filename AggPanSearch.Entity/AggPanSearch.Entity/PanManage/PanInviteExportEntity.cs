using System;
using Newtonsoft.Json;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations.Schema;
using AggPanSearch.Util;

namespace AggPanSearch.Entity.PanManage
{
    /// <summary>
    /// 描 述：下级上传网盘 Cookie 后的资源导出记录实体（pan_invitecookie，原表名 pan_inviteexport，2026-12-10 更名）
    /// 前台"上传网盘Cookie"面板提交后写入一条：名称、网盘Cookie（加密存储）、
    /// 网盘类型、是否导出静态站点、是否导出资源表格、来源IP、上传时间
    /// </summary>
    [Table("pan_invitecookie")]
    public class PanInviteExportEntity : BaseEntity
    {
        /// <summary>用户手机号（对应数据库 Mobile 列，长度 20；取自"下级查询"页验证成功的下级手机号）</summary>
        [Description("手机号")]
        public string Mobile { get; set; }

        /// <summary>用户自定义名称（对应数据库 Name 列，可为空；为空时前台展示手机号）</summary>
        [Description("名称")]
        public string Name { get; set; }

        /// <summary>网盘 Cookie（AES 加密后 Base64 存储，不落明文）</summary>
        [Description("网盘Cookie")]
        public string Cookie { get; set; }

        /// <summary>网盘类型（中文名，如"夸克网盘"）</summary>
        [Description("网盘类型")]
        public string PanType { get; set; }

        /// <summary>是否导出静态站点：1 是，0 否</summary>
        [Description("是否导出静态站点")]
        public int IsExportSite { get; set; }

        /// <summary>导出静态站点时间（前台「开始生成」成功回写）</summary>
        [JsonConverter(typeof(DateTimeJsonConverter))]
        [Description("导出静态站点时间")]
        public DateTime? ExportSiteTime { get; set; }

        /// <summary>是否导出资源表格：1 是，0 否</summary>
        [Description("是否导出资源表格")]
        public int IsExportTable { get; set; }

        /// <summary>导出资源表格时间（前台「导出资源表格」成功回写）</summary>
        [JsonConverter(typeof(DateTimeJsonConverter))]
        [Description("导出资源表格时间")]
        public DateTime? ExportTableTime { get; set; }

        /// <summary>来源IP</summary>
        [Description("来源IP")]
        public string Ip { get; set; }

        /// <summary>
        /// 「检查分类」执行结果（对应数据库 CheckCategoryMsg 列）：
        /// 记录检查时间、检查是否通过、根目录是否存在「采集资源」文件夹、
        /// 以及「采集资源」文件夹下的文件夹名称清单。
        /// </summary>
        [Description("检查分类结果")]
        public string CheckCategoryMsg { get; set; }

        /// <summary>
        /// 「检查分类」执行时间（对应数据库 CheckCategoryTime 列）：最后一次点击「检查分类」的时间。
        /// </summary>
        [JsonConverter(typeof(DateTimeJsonConverter))]
        [Description("检查分类时间")]
        public DateTime? CheckCategoryTime { get; set; }

        /// <summary>上传时间</summary>
        [JsonConverter(typeof(DateTimeJsonConverter))]
        [Description("上传时间")]
        public DateTime? CreateTime { get; set; }
    }
}
