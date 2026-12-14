using System.Collections.Generic;

namespace AggPanSearch.PanTool.Quark
{
    /// <summary>转存任务（task 接口）的轮询结果。</summary>
    public sealed class QuarkTaskResult
    {
        /// <summary>转存后的顶层文件/目录 fid（用于创建分享）。</summary>
        public List<string> TopFids { get; set; } = new List<string>();

        public string Message { get; set; } = string.Empty;
    }
}
