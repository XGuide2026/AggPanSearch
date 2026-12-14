using System;
using System.Collections.Generic;
using System.Net;
using System.Text;

namespace AggPanSearch.Util
{
    /// <summary>
    /// 描 述：资源表格（.html）生成器。
    /// 前台「一键导出资源表格」在文件格式选择 Markdown 时，压缩包内除 「Markdown格式」文件夹外，
    /// 还会附带一个「HTML格式(可支持上传到飞书)」文件夹：
    /// 一个总 html（所有分类的资源汇总）+ 每个有资源的分类一个 html 文件（无资源的分类不生成文件）。
    /// Web 层只负责数据装配（把实体映射为 Sheet/Row），本类只负责 html 格式，不依赖业务实体。
    /// </summary>
    public static class ResourceTableHtmlBuilder
    {
        /// <summary>
        /// 单条资源的 html 内容：资源名称为 h2，其余为 p 标签。
        /// 字段固定顺序：文件大小 → 分享链接 → 资源图片 → 资源介绍；图片在文件大小、分享链接之后输出（与 markdown 口径一致），
        /// 仅文件大小保留字段名（<strong>），分享链接输出为可点击的超链接（rel="noopener noreferrer"，与飞书富文本兼容）。
        /// </summary>
        private static string BuildResource(ResourceTableExcelBuilder.Row row, HashSet<string> keys)
        {
            var sb = new StringBuilder(256);

            // 资源名称：h2
            sb.Append("<h2>").Append(Enc(Line(row.Title))).Append("</h2>\n");
            if (keys.Contains("size"))
            {
                sb.Append("<p><strong>文件大小：</strong>").Append(Enc(Line(row.FileSize))).Append("</p>\n");
            }
            if (keys.Contains("url"))
            {
                string url = Line(row.Url);
                sb.Append("<p><a href=\"").Append(Enc(url)).Append("\" rel=\"noopener noreferrer\">").Append(Enc(url)).Append("</a></p>\n");
            }
            if (keys.Contains("image") && !string.IsNullOrWhiteSpace(row.Image))
            {
                sb.Append("<p><img src=\"").Append(Enc(Line(row.Image))).Append("\" alt=\"资源图片\" /></p>\n");
            }
            if (keys.Contains("intro") && !string.IsNullOrWhiteSpace(row.Intro))
            {
                sb.Append("<p>").Append(Enc(Line(row.Intro))).Append("</p>\n");
            }

            return sb.ToString();
        }

        /// <summary>去掉首尾空白并把内部换行/回车替换为空格，保证单行占位</summary>
        private static string Line(string value)
        {
            string s = (value ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
            return s;
        }

        /// <summary>HTML 转义，防止资源文本里的特殊字符破坏文档结构</summary>
        private static string Enc(string value)
        {
            return WebUtility.HtmlEncode(value ?? string.Empty);
        }

        /// <summary>
        /// 解析勾选列：仅接受 title/url/size/image/intro，按传入顺序去重；
        /// title、url 为必选列兜底（与 ResourceTableMarkdownBuilder 口径一致）。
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
        /// 生成 HTML 导出包的全部文件（entryName → 完整 html 文档内容）：
        /// 第一个为总 html（文件名固定为「资源分类汇总.html」），其余为每个有资源的分类各一个 html 文件（文件名=分类名）；
        /// 无资源的分类不生成文件。HTML 正文中分类为 h1、资源名称为 h2，输出完整 HTML 文档（含 meta charset=utf-8），
        /// 可直接作为 .html 文件上传到飞书，或复制正文粘贴到飞书文档。
        /// </summary>
        public static Dictionary<string, string> BuildEntries(List<ResourceTableExcelBuilder.Sheet> sheets, IList<string> columnKeys)
        {
            HashSet<string> keys = ResolveKeys(columnKeys);
            var entries = new Dictionary<string, string>(StringComparer.Ordinal);

            // 总 html：所有分类资源汇总，文件名固定
            string mainHtml = BuildMainDocument(sheets, keys);
            entries["资源分类汇总.html"] = WrapDocument("资源分类汇总", mainHtml);

            foreach (ResourceTableExcelBuilder.Sheet sheet in sheets ?? new List<ResourceTableExcelBuilder.Sheet>())
            {
                if (sheet == null || sheet.Rows == null || sheet.Rows.Count == 0)
                {
                    continue;
                }
                string catName = string.IsNullOrWhiteSpace(sheet.Name) ? "未分类" : sheet.Name;
                entries[CleanFileName(catName) + ".html"] = WrapDocument(catName, BuildCategoryDocument(sheet, keys));
            }
            return entries;
        }

        /// <summary>总 html：各分类 h1 → 各资源（资源名称为 h2）</summary>
        private static string BuildMainDocument(List<ResourceTableExcelBuilder.Sheet> sheets, HashSet<string> keys)
        {
            var sb = new StringBuilder(2048);
            foreach (ResourceTableExcelBuilder.Sheet sheet in sheets ?? new List<ResourceTableExcelBuilder.Sheet>())
            {
                if (sheet == null || sheet.Rows == null || sheet.Rows.Count == 0)
                {
                    continue;
                }
                sb.Append("<h1>").Append(Enc(Line(string.IsNullOrWhiteSpace(sheet.Name) ? "未分类" : sheet.Name))).Append("</h1>\n");
                foreach (ResourceTableExcelBuilder.Row row in sheet.Rows)
                {
                    sb.Append(BuildResource(row, keys));
                }
            }
            return sb.ToString();
        }

        /// <summary>分类 html：h1 分类名 + 该分类的资源（资源名称为 h2）</summary>
        private static string BuildCategoryDocument(ResourceTableExcelBuilder.Sheet sheet, HashSet<string> keys)
        {
            var sb = new StringBuilder(1024);
            sb.Append("<h1>").Append(Enc(Line(string.IsNullOrWhiteSpace(sheet.Name) ? "未分类" : sheet.Name))).Append("</h1>\n");
            foreach (ResourceTableExcelBuilder.Row row in sheet.Rows)
            {
                sb.Append(BuildResource(row, keys));
            }
            return sb.ToString();
        }

        /// <summary>包裹为完整 HTML 文档：可直接上传到飞书的 .html 文件</summary>
        private static string WrapDocument(string title, string bodyHtml)
        {
            var sb = new StringBuilder(512);
            sb.Append("<!DOCTYPE html>\n");
            sb.Append("<html lang=\"zh-CN\">\n");
            sb.Append("<head>\n");
            sb.Append("<meta charset=\"utf-8\" />\n");
            sb.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1.0\" />\n");
            sb.Append("<title>").Append(Enc(Line(title))).Append("</title>\n");
            sb.Append("</head>\n");
            sb.Append("<body>\n");
            sb.Append(bodyHtml);
            sb.Append("</body>\n");
            sb.Append("</html>\n");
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