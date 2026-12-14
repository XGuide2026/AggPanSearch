namespace AggPanSearch.PanTool.Quark
{
    /// <summary>分享内的单个文件/目录条目。</summary>
    public sealed class QuarkShareFile
    {
        public string Fid { get; set; } = string.Empty;

        public string ShareFidToken { get; set; } = string.Empty;

        public string FileName { get; set; } = string.Empty;

        public bool IsDir { get; set; }

        public long Size { get; set; }
    }
}
