using System;

namespace AggPanSearch.Business.PanManage.Quark
{
    /// <summary>
    /// 描 述：网盘文件夹名规范化工具。
    /// 转存建目录时会净化目录名（去非法字符、限长），比较目录名时需要用同一套规则，
    /// 否则"资源分类"名称与网盘中的实际目录名会因净化差异而对不上。
    /// </summary>
    public static class QuarkFolderName
    {
        /// <summary>目录名最大长度。</summary>
        public const int MaxFolderNameLength = 100;

        /// <summary>
        /// 净化网盘文件夹名称：去掉首尾空白与点、把 \/:*?"&lt;&gt;| 替换为下划线并限长。
        /// 清理后为空表示不使用该级目录。
        /// </summary>
        public static string Sanitize(string name)
        {
            string text = (name ?? string.Empty).Trim().Trim('.');
            char[] invalidChars = new char[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' };
            foreach (char c in invalidChars)
            {
                if (text.IndexOf(c) >= 0)
                {
                    text = text.Replace(c, '_');
                }
            }
            text = text.Trim().Trim('.');
            if (text.Length > MaxFolderNameLength)
            {
                text = text.Substring(0, MaxFolderNameLength).Trim().Trim('.');
            }
            return text;
        }
    }
}
