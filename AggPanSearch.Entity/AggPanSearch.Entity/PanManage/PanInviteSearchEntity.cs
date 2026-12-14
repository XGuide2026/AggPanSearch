using System;
using Newtonsoft.Json;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations.Schema;
using AggPanSearch.Util;

namespace AggPanSearch.Entity.PanManage
{
    /// <summary>
    /// 描 述：邀请搜索记录实体（pan_invitesearch）
    /// 前台"查询下级"页每次查询 tg.bd.cn 团队接口写一条：查询手机号、来源IP、是否邀请、Msg、接口返回的 data JSON
    /// </summary>
    [Table("pan_invitesearch")]
    public class PanInviteSearchEntity : BaseEntity
    {
        /// <summary>查询手机号（关键字）</summary>
        [Description("查询手机号")]
        public string Keywords { get; set; }

        /// <summary>查询来源IP</summary>
        [Description("来源IP")]
        public string Ip { get; set; }

        /// <summary>是否邀请：接口返回 data.count>=1 为 1，否则 0</summary>
        [Description("是否邀请")]
        public int? IsInvite { get; set; }

        /// <summary>查询到的成员数量（接口返回 data.count）</summary>
        [Description("成员数量")]
        public int? MemberCount { get; set; }

        /// <summary>接口返回 Msg 字段（如"查询成功"）</summary>
        [Description("接口消息")]
        public string Msg { get; set; }

        /// <summary>接口返回的 data 对象整体 JSON（含 count/data 数组/zx_count/is_all_invite）</summary>
        [Description("接口返回数据")]
        public string DataJson { get; set; }

        /// <summary>查询时间</summary>
        [JsonConverter(typeof(DateTimeJsonConverter))]
        [Description("查询时间")]
        public DateTime? CreateTime { get; set; }
    }
}