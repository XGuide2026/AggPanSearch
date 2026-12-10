using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NPOI.SS.UserModel;
using NPOI.XSSF.UserModel;

namespace AggPanSearch.Util
{
    /// <summary>
    /// 描 述：资源表格（.xlsx）生成器。
    /// 前台「一键导出资源表格」使用：把当前网盘Cookie已转存分享的资源按分类生成工作簿，
    /// 每个资源分类一个工作表（Sheet），可直接用 Excel / WPS 打开。
    /// Web 层只负责数据装配（把实体映射为 Row），本类只负责格式，不依赖业务实体。
    /// </summary>
    public static class ResourceTableExcelBuilder
    {
        /// <summary>工作表的一行资源记录</summary>
        public sealed class Row
        {
            public string Title = string.Empty;
            public string PanType = string.Empty;
            public string Url = string.Empty;
            public string Code = string.Empty;
            public string FileSize = string.Empty;
            public string FileCount = string.Empty;
            public string Validity = string.Empty;
            public string Image = string.Empty;
            public string Intro = string.Empty;
        }

        /// <summary>一个分类对应的工作表</summary>
        public sealed class Sheet
        {
            public string Name = string.Empty;
            public List<Row> Rows = new List<Row>();
        }

        /// <summary>一个可输出列：表头、取值方式、是否自动换行与是否输出为超链接</summary>
        private sealed class ColumnDef
        {
            public readonly string Header;
            public readonly Func<Row, string> Getter;
            public readonly bool Wrap;
            public readonly bool Link;

            public ColumnDef(string header, Func<Row, string> getter, bool wrap = false, bool link = false)
            {
                Header = header;
                Getter = getter;
                Wrap = wrap;
                Link = link;
            }
        }

        /// <summary>全部数据列，key 为列标识（不区分大小写）。可勾选列：title/url/size/image/intro</summary>
        private static readonly Dictionary<string, ColumnDef> AllColumns = new Dictionary<string, ColumnDef>(StringComparer.OrdinalIgnoreCase)
        {
            ["title"] = new ColumnDef("资源名称", r => r.Title),
            ["panType"] = new ColumnDef("网盘类型", r => r.PanType),
            ["url"] = new ColumnDef("分享链接", r => r.Url, link: true),
            ["code"] = new ColumnDef("提取码", r => r.Code),
            ["size"] = new ColumnDef("文件大小", r => r.FileSize),
            ["count"] = new ColumnDef("文件个数", r => r.FileCount),
            ["validity"] = new ColumnDef("有效期", r => r.Validity),
            ["image"] = new ColumnDef("资源图片", r => r.Image),
            ["intro"] = new ColumnDef("资源介绍", r => r.Intro, true),
        };

        /// <summary>全列输出顺序（与旧版列头顺序一致）</summary>
        private static readonly string[] DefaultKeys = { "title", "panType", "url", "code", "size", "count", "validity", "image", "intro" };

        /// <summary>把列标识列表解析为有序列定义：按传入顺序去重、忽略非法标识；为空则回退全列</summary>
        private static List<ColumnDef> ResolveColumns(IList<string> columnKeys)
        {
            var result = new List<ColumnDef>();
            if (columnKeys != null)
            {
                foreach (string key in columnKeys)
                {
                    if (key != null && AllColumns.TryGetValue(key.Trim(), out ColumnDef def) && !result.Contains(def))
                    {
                        result.Add(def);
                    }
                }
            }
            if (result.Count == 0)
            {
                foreach (string key in DefaultKeys)
                {
                    result.Add(AllColumns[key]);
                }
            }
            return result;
        }

        /// <summary>
        /// 把各分类资源生成 .xlsx 工作簿字节（输出全列，兼容旧调用）。
        /// sheet 名自动清洗：去非法字符、去首尾空白/撇号、截断 31 字符、空名回退"未分类"、重名自动加序号。
        /// </summary>
        public static byte[] BuildXlsx(List<Sheet> sheets)
        {
            return BuildXlsx(sheets, null);
        }

        /// <summary>
        /// 按选中的列生成 .xlsx 工作簿字节。
        /// columnKeys 为列标识（title/url/size/image/intro 等），按传入顺序输出去重、非法标识忽略；
        /// 为 null 或解析后为空时输出全列。sheet 名清洗规则同上。
        /// </summary>
        public static byte[] BuildXlsx(List<Sheet> sheets, IList<string> columnKeys)
        {
            List<ColumnDef> columns = ResolveColumns(columnKeys);
            XSSFWorkbook workbook = new XSSFWorkbook();
            try
            {
                // 表头样式：加粗 + 灰底 + 居中
                ICellStyle headStyle = workbook.CreateCellStyle();
                headStyle.Alignment = HorizontalAlignment.Center;
                headStyle.VerticalAlignment = VerticalAlignment.Center;
                headStyle.FillForegroundColor = NPOI.HSSF.Util.HSSFColor.Grey25Percent.Index;
                headStyle.FillPattern = FillPattern.SolidForeground;
                IFont headFont = workbook.CreateFont();
                headFont.IsBold = true;
                headStyle.SetFont(headFont);

                // 数据单元格样式：垂直居中 + 左对齐（含自动换行的介绍列单独处理）
                ICellStyle textStyle = workbook.CreateCellStyle();
                textStyle.VerticalAlignment = VerticalAlignment.Center;
                textStyle.Alignment = HorizontalAlignment.Left;
                ICellStyle introStyle = workbook.CreateCellStyle();
                introStyle.VerticalAlignment = VerticalAlignment.Center;
                introStyle.Alignment = HorizontalAlignment.Left;
                introStyle.WrapText = true;

                // 超链接单元格样式：蓝色 + 下划线（分享链接列可点击）
                ICellStyle linkStyle = workbook.CreateCellStyle();
                linkStyle.VerticalAlignment = VerticalAlignment.Center;
                linkStyle.Alignment = HorizontalAlignment.Left;
                IFont linkFont = workbook.CreateFont();
                linkFont.Color = NPOI.HSSF.Util.HSSFColor.Blue.Index;
                linkFont.Underline = FontUnderlineType.Single;
                linkStyle.SetFont(linkFont);

                var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (Sheet sheet in sheets ?? new List<Sheet>())
                {
                    string sheetName = SafeSheetName(sheet.Name, usedNames);
                    ISheet ws = workbook.CreateSheet(sheetName);

                    // 表头行
                    IRow headRow = ws.CreateRow(0);
                    headRow.HeightInPoints = 20;
                    for (int c = 0; c < columns.Count; c++)
                    {
                        ICell cell = headRow.CreateCell(c);
                        cell.SetCellValue(columns[c].Header);
                        cell.CellStyle = headStyle;
                    }
                    ws.CreateFreezePane(0, 1);

                    // 数据行
                    int r = 1;
                    foreach (Row row in sheet?.Rows ?? new List<Row>())
                    {
                        IRow dataRow = ws.CreateRow(r++);
                        for (int c = 0; c < columns.Count; c++)
                        {
                            SetCell(dataRow, c, columns[c].Getter(row),
                                columns[c].Wrap ? introStyle : textStyle,
                                columns[c].Link ? linkStyle : null);
                        }
                    }

                    // 列宽：按内容 UTF-8 字节数自适应，上限 60 字符（分享链接列不强制换行，交由 Excel 缩放）
                    for (int c = 0; c < columns.Count; c++)
                    {
                        int max = columns[c].Header.Length;
                        for (int i = 1; i < r; i++)
                        {
                            IRow row = ws.GetRow(i);
                            string v = row?.GetCell(c)?.StringCellValue ?? string.Empty;
                            int len = Encoding.UTF8.GetByteCount(v);
                            if (len > max) max = len;
                        }
                        int width = Math.Min(60, max + 2);
                        if (width < 8) width = 8;
                        ws.SetColumnWidth(c, width * 256);
                    }
                }

                using (MemoryStream ms = new MemoryStream())
                {
                    // leaveOpen: true —— NPOI 2.8.x 的 XSSFWorkbook.Write(stream) 会关闭传入流，
                    // 若不保留则后续 ms.Flush()/ms.Position=0 会抛 ObjectDisposedException
                    workbook.Write(ms, true);
                    ms.Flush();
                    ms.Position = 0;
                    return ms.ToArray();
                }
            }
            finally
            {
                workbook.Close();
            }
        }

        /// <summary>
        /// 写一个字符串单元格；linkStyle 非空且值为合法 http(s) 地址时，附带可点击超链接（创建失败时回落普通文本样式）。
        /// </summary>
        private static void SetCell(IRow row, int column, string value, ICellStyle style, ICellStyle linkStyle)
        {
            ICell cell = row.CreateCell(column);
            cell.SetCellValue(value ?? string.Empty);
            if (linkStyle != null && !string.IsNullOrWhiteSpace(value))
            {
                try
                {
                    string trimmed = value.Trim();
                    if (Uri.TryCreate(trimmed, UriKind.Absolute, out Uri uri)
                        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                    {
                        IHyperlink link = cell.Sheet.Workbook.GetCreationHelper().CreateHyperlink(HyperlinkType.Url);
                        link.Address = uri.AbsoluteUri;
                        cell.Hyperlink = link;
                        cell.CellStyle = linkStyle;
                        return;
                    }
                }
                catch
                {
                    // 个别特殊字符 URL 创建超链接失败时忽略，回落到普通文本样式
                }
            }
            cell.CellStyle = style;
        }

        /// <summary>
        /// 清洗 sheet 名：去非法字符（[ ] : * ? / \）、去首尾空白与撇号、截断 31 字符；
        /// 空名回退"未分类"；重名时追加 (2)/(3)… 序号保证唯一。
        /// </summary>
        private static string SafeSheetName(string name, HashSet<string> used)
        {
            const string illegal = "[]:*?/\\";
            var sb = new StringBuilder(32);
            foreach (char c in (name ?? string.Empty).Trim())
            {
                if (illegal.IndexOf(c) >= 0) continue;
                sb.Append(c);
            }
            string baseName = sb.ToString().Trim().Trim('\'');
            if (baseName.Length == 0) baseName = "未分类";
            if (baseName.Length > 31) baseName = baseName.Substring(0, 31);

            string candidate = baseName;
            int seq = 2;
            while (used.Contains(candidate))
            {
                string suffix = "(" + seq + ")";
                candidate = (baseName.Length > 31 - suffix.Length ? baseName.Substring(0, 31 - suffix.Length) : baseName) + suffix;
                seq++;
            }
            used.Add(candidate);
            return candidate;
        }
    }
}
