using System;

namespace AggPanSearch.Model.Param.PanManage
{
    /// <summary>
    /// 描 述：短链接转换查询参数（pan_shorturl）
    /// </summary>
    public class PanShortUrlListParam
    {
        /// <summary>关键词（资源名称 / 网盘链接 / 短链接码，模糊匹配）</summary>
        public string keyword { get; set; }

        /// <summary>跳转模式：0=中转页跳转，1=自动跳转，2=推特短链接跳转，空=全部</summary>
        public int? auto_redirect { get; set; }

        /// <summary>创建时间开始（含当天）</summary>
        public DateTime? startTime { get; set; }

        /// <summary>创建时间结束（含当天）</summary>
        public DateTime? endTime { get; set; }
    }
}
