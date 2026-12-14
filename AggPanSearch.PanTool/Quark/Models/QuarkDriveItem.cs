namespace AggPanSearch.PanTool.Quark
{
    /// <summary>「我的网盘」目录下的直接子项（文件夹或文件）。</summary>
    public sealed class QuarkDriveItem
    {
        /// <summary>条目 fid（目录 fid 用于下钻查询）。</summary>
        public string Fid { get; set; } = string.Empty;

        /// <summary>条目名称（文件夹名 / 文件名）。</summary>
        public string FileName { get; set; } = string.Empty;

        /// <summary>是否为文件夹。</summary>
        public bool IsDir { get; set; }
    }
}
