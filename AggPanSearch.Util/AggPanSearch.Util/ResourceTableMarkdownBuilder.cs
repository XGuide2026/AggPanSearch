using System;
using System.Collections.Generic;
using System.Text;

namespace AggPanSearch.Util
{
    /// <summary>
    /// 描 述：资源表格（.md Markdown）生成器。
    /// 前台「一键导出资源表格」在文件格式选择 Markdown 时使用：
    /// 生成一个总 md（所有分类的资源汇总）+ 每个有资源的分类一个 md 文件（无资源的分类不生成文件），
    /// 打包为 zip 由 Web 层返回下载。
    /// Web 层只负责数据装配（把实体映射为 Sheet/Row），本类只负责 md 格式，不依赖业务实体。
    /// </summary>
    public static class ResourceTableMarkdownBuilder
    {
        /// <summary>
        /// 单条资源的 md 内容：二级标题（资源名称）+ 勾选字段。
        /// 字段固定顺序：文件大小 → 分享链接 → 资源图片 → 资源介绍；
        /// 仅文件大小保留字段名（字段名与值分行显示），其余字段只输出值，字段之间以空行分隔。
        /// </summary>
        private static string BuildResource(ResourceTableExcelBuilder.Row row, HashSet<string> keys)
        {
            var sb = new StringBuilder(256);

            // 资源名称：二级标题（title 为必选列，始终输出）
            sb.Append("## ").Append(Line(row.Title)).Append('\n').Append('\n');

            if (keys.Contains("size"))
            {
                // 文件大小：字段名与值保持在同一行（**文件大小：**4M）
                sb.Append("**文件大小：**").Append(Line(row.FileSize)).Append('\n').Append('\n');
            }
            if (keys.Contains("url"))
            {
                sb.Append(Line(row.Url)).Append('\n').Append('\n');
            }
            if (keys.Contains("image") && !string.IsNullOrWhiteSpace(row.Image))
            {
                // 资源图片：markdown 图片语法 ![](url)
                sb.Append("![](").Append(Line(row.Image)).Append(')').Append('\n').Append('\n');
            }
            if (keys.Contains("intro") && !string.IsNullOrWhiteSpace(row.Intro))
            {
                sb.Append(Line(row.Intro)).Append('\n').Append('\n');
            }

            return sb.ToString();
        }

        /// <summary>去掉首尾空白并把内部换行/回车替换为空格，保证单行占位</summary>
        private static string Line(string value)
        {
            string s = (value ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
            return s;
        }

        /// <summary>
        /// 解析勾选列：仅接受 title/url/size/image/intro，按传入顺序去重；
        /// title、url 为必选列兜底（与 Web 层 ParseTableColumns 口径一致）。
        /// </summary>
        private static HashSet<string> ResolveKeys(IList<string> columnKeys)
        {
            var valid = new[] { "title", "url", "size", "image", "intro" };
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (columnKeys != null)
            {
                foreach (string key in columnKeys)
                {
                    string k = (key ?? string.Empty).Trim().ToLowerInvariant();
                    if (Array.IndexOf(valid, k) >= 0)
                    {
                        set.Add(k);
                    }
                }
            }
            set.Add("title");
            set.Add("url");
            return set;
        }

        /// <summary>
        /// 生成 Markdown 导出包的全部文件（entryName → 内容）：
        /// 第一个为总 md（文件名固定为「资源分类汇总.md」），其余为每个有资源的分类各一个 md 文件（文件名=分类名）；
        /// 无资源的分类不生成文件。md 正文中分类为一级标题、资源名称为二级标题。
        /// </summary>
        public static Dictionary<string, string> BuildEntries(List<ResourceTableExcelBuilder.Sheet> sheets, IList<string> columnKeys)
        {
            HashSet<string> keys = ResolveKeys(columnKeys);
            var entries = new Dictionary<string, string>(StringComparer.Ordinal);

            // 总 md：所有分类资源汇总，文件名固定
            string mainDoc = BuildMainDocument(sheets, keys);
            entries["资源分类汇总.md"] = mainDoc;

            foreach (ResourceTableExcelBuilder.Sheet sheet in sheets ?? new List<ResourceTableExcelBuilder.Sheet>())
            {
                if (sheet == null || sheet.Rows == null || sheet.Rows.Count == 0)
                {
                    // 该分类没有资源：不创建文件
                    continue;
                }
                entries[CleanFileName(string.IsNullOrWhiteSpace(sheet.Name) ? "未分类" : sheet.Name) + ".md"] = BuildCategoryDocument(sheet, keys);
            }
            return entries;
        }

        /// <summary>总 md：各分类一级标题 → 各资源（资源名称为二级标题）</summary>
        private static string BuildMainDocument(List<ResourceTableExcelBuilder.Sheet> sheets, HashSet<string> keys)
        {
            var sb = new StringBuilder(2048);
            foreach (ResourceTableExcelBuilder.Sheet sheet in sheets ?? new List<ResourceTableExcelBuilder.Sheet>())
            {
                if (sheet == null || sheet.Rows == null || sheet.Rows.Count == 0)
                {
                    continue;
                }
                sb.Append("# ").Append(Line(string.IsNullOrWhiteSpace(sheet.Name) ? "未分类" : sheet.Name)).Append('\n').Append('\n');
                foreach (ResourceTableExcelBuilder.Row row in sheet.Rows)
                {
                    sb.Append(BuildResource(row, keys));
                }
            }
            return sb.ToString();
        }

        /// <summary>分类 md：分类一级标题 + 该分类的资源（资源名称为二级标题）</summary>
        private static string BuildCategoryDocument(ResourceTableExcelBuilder.Sheet sheet, HashSet<string> keys)
        {
            var sb = new StringBuilder(1024);
            sb.Append("# ").Append(Line(string.IsNullOrWhiteSpace(sheet.Name) ? "未分类" : sheet.Name)).Append('\n').Append('\n');
            foreach (ResourceTableExcelBuilder.Row row in sheet.Rows)
            {
                sb.Append(BuildResource(row, keys));
            }
            return sb.ToString();
        }

        /// <summary>清洗文件名：替换非法字符为 _，去首尾空白与点；空结果回退 fallback。</summary>
        private static string CleanFileName(string name)
        {
            string s = (name ?? string.Empty).Trim();
            if (s.Length == 0) { return "分类资源"; }
            char[] invalid = System.IO.Path.GetInvalidFileNameChars();
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                sb.Append(Array.IndexOf(invalid, c) >= 0 ? '_' : c);
            }
            string r = sb.ToString().Trim().Trim('.');
            return r.Length > 0 ? r : "分类资源";
        }
    }
}