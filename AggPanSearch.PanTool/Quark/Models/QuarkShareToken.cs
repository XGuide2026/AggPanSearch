namespace AggPanSearch.PanTool.Quark
{
    /// <summary>分享 token 接口返回的分享信息。</summary>
    public sealed class QuarkShareToken
    {
        public string Stoken { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;

        /// <summary>分享者昵称，可能为空。</summary>
        public string AuthorName { get; set; } = string.Empty;
    }
}
