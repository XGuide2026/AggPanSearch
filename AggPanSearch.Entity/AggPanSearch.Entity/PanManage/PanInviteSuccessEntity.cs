using System;
using Newtonsoft.Json;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations.Schema;
using AggPanSearch.Util;

namespace AggPanSearch.Entity.PanManage
{
    /// <summary>
    /// 描 述：邀请成功成员明细实体（pan_invitesuccess）
    /// 由 pan_invitesearch 的 datajson 解析而来：每个团队成员一条记录。
    /// 查询维度字段（Keywords/Ip/IsInvite/CreateTime）冗余自 pan_invitesearch，便于按成员独立检索。
    /// </summary>
    [Table("pan_invitesuccess")]
    public class PanInviteSuccessEntity : BaseEntity
    {
        /// <summary>查询手机号（关键字，冗余自 pan_invitesearch）</summary>
        [Description("查询手机号")]
        public string Keywords { get; set; }

        /// <summary>查询来源IP（冗余自 pan_invitesearch）</summary>
        [Description("来源IP")]
        public string Ip { get; set; }

        /// <summary>是否邀请：1=是，0=否（冗余自 pan_invitesearch）</summary>
        [Description("是否邀请")]
        public int? IsInvite { get; set; }

        /// <summary>查询时间（冗余自 pan_invitesearch）</summary>
        [JsonConverter(typeof(DateTimeJsonConverter))]
        [Description("查询时间")]
        public DateTime? CreateTime { get; set; }

        /// <summary>成员UID（datajson.data[].uid）</summary>
        [Description("成员UID")]
        public string Uid { get; set; }

        /// <summary>成员等级（datajson.data[].level，一级/二级）</summary>
        [Description("成员等级")]
        public string Level { get; set; }

        /// <summary>成员昵称（datajson.data[].name）</summary>
        [Description("成员昵称")]
        public string Name { get; set; }

        /// <summary>成员手机号（datajson.data[].phone）</summary>
        [Description("成员手机号")]
        public string Phone { get; set; }

        /// <summary>是否有下级（datajson.data[].has_next_team，1=有，0=无）</summary>
        [Description("是否有下级")]
        public string HasNextTeam { get; set; }

        /// <summary>是否开通会员（datajson.data[].invited_open_vip，1=是，0=否）</summary>
        [Description("是否开通会员")]
        public int? InvitedOpenVip { get; set; }

        /// <summary>成员状态（datajson.data[].status）</summary>
        [Description("成员状态")]
        public string Status { get; set; }

        /// <summary>成员注册时间（datajson.data[].created_at）</summary>
        [JsonConverter(typeof(DateTimeJsonConverter))]
        [Description("成员注册时间")]
        public DateTime? MemberCreateTime { get; set; }

        /// <summary>余额（datajson.data[].money）</summary>
        [Description("下级收入")]
        public int? Money { get; set; }

        /// <summary>提现金额（datajson.data[].cy_money）</summary>
        [Description("我的奖励")]
        public int? CyMoney { get; set; }

        /// <summary>出局次数（datajson.data[].cj_num）</summary>
        [Description("出局次数")]
        public int? CjNum { get; set; }
    }
}