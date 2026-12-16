namespace AggPanSearch.Entity.PanManage
{
    /// <summary>
    /// 描 述：短链接访问客户端类型常量（用于每日浏览统计分类累计）
    /// </summary>
    public static class ShortUrlClientType
    {
        /// <summary>未知客户端（User-Agent 为空或无法识别，如爬虫）</summary>
        public const int Unknown = 0;

        /// <summary>移动端（手机 / 平板 / 微信内置浏览器等）</summary>
        public const int Mobile = 1;

        /// <summary>电脑端（Windows / macOS / Linux 桌面浏览器）</summary>
        public const int Desktop = 2;
    }
}
