using System;
using Newtonsoft.Json;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using AggPanSearch.Util;

namespace AggPanSearch.Entity.PanManage
{
    /// <summary>
    /// 描 述：前台用户"一键转存并分享"记录实体类
    /// 注：字段全部来自 pan_source（本地资源表），另外新增 Mobile（手机号）、PanInviteExportId（网盘CookieID，即 pan_inviteexport 主键）
    /// </summary>
    [Table("pan_source_share")]
    public class PanSourceShareEntity : BaseModifyEntity
    {
        /// <summary>提取码</summary>
        public string Code { get; set; }

        /// <summary>内容</summary>
        public string Content { get; set; }

        /// <summary>转存原链接（转存前的原始分享链接，用于与 pan_source.Url 相同的判重）</summary>
        public string OriginalUrl { get; set; }

        /// <summary>夸克标识（转存后新文件在用户网盘中的父目录ID）</summary>
        public string Fid { get; set; }

        /// <summary>是否删除 0=正常 1=软删除</summary>
        public byte? IsDelete { get; set; }

        /// <summary>0正常 1临时文件</summary>
        public int? IsTime { get; set; }

        /// <summary>是否置顶 0=否 1=是</summary>
        public byte? IsTop { get; set; }

        /// <summary>0夸克网盘 1阿里网盘 2百度网盘 3UC网盘 4迅雷网盘</summary>
        public int? IsType { get; set; }

        /// <summary>状态 0=后台添加 1=用户添加</summary>
        public byte? IsUser { get; set; }

        /// <summary>浏览量</summary>
        public int? PageViews { get; set; }

        /// <summary>排序</summary>
        public int? Sort { get; set; }

        /// <summary>分类ID（对应 pan_source_category 主键）</summary>
        public int? SourceCategoryId { get; set; }

        /// <summary>状态 0=禁用 1=启用</summary>
        public int? Status { get; set; }

        /// <summary>资源名称</summary>
        [Required(ErrorMessage = "资源名称不能为空")]
        [StringLength(255, ErrorMessage = "资源名称长度不能超过255个字符")]
        public string Title { get; set; }

        /// <summary>资源地址（转存成功后生成的新分享链接）</summary>
        [Required(ErrorMessage = "资源地址不能为空")]
        public string Url { get; set; }

        /// <summary>资源介绍</summary>
        public string VodContent { get; set; }

        /// <summary>资源图片</summary>
        public string VodPic { get; set; }

        /// <summary>文件个数：转存时从本地资源表拷贝，NULL 表示未分析</summary>
        public int? FileCount { get; set; }

        /// <summary>文件大小：单位 M（转存时从本地资源表拷贝，按 1024 进制换算），NULL 表示未分析</summary>
        public int? FileSize { get; set; }

        /// <summary>资源有效期：网盘分享页原文（如 永久有效）</summary>
        public string ShareValidityPeriod { get; set; }

        /// <summary>手机号（用户标识，与 pan_inviteexport.Mobile 一致）</summary>
        [StringLength(20, ErrorMessage = "手机号长度不能超过20个字符")]
        public string Mobile { get; set; }

        /// <summary>网盘CookieID（pan_inviteexport 主键）</summary>
        public long? PanInviteExportId { get; set; }
    }
}