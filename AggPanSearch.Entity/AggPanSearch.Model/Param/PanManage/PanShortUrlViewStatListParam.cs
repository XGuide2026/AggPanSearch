using System;

namespace AggPanSearch.Model.Param.PanManage
{
    /// <summary>
    /// 描 述：短链接每日浏览统计查询参数（pan_shorturl_viewstat）
    /// </summary>
    public class PanShortUrlViewStatListParam
    {
        /// <summary>关键词（资源名称 / 短链接码 / 原网盘链接，模糊匹配）</summary>
        public string keyword { get; set; }

        /// <summary>短链接码（=原链接 share 标识）：仅查某个短码的每日明细时传</summary>
        public string shortKey { get; set; }

        /// <summary>短链接转换记录 Id（pan_shorturl.Id）</summary>
        public long? shortUrlId { get; set; }

        /// <summary>统计日期开始（含当天）</summary>
        public DateTime? startTime { get; set; }

        /// <summary>统计日期结束（含当天）</summary>
        public DateTime? endTime { get; set; }
    }
}
