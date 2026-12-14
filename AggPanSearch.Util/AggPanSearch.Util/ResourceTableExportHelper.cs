using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace AggPanSearch.Util
{
    /// <summary>
    /// 描 述：资源表格导出的通用助手。
    /// 前台「一键导出资源表格」（Console/Start）与后台「本地资源」导出共用同一套格式生成器
    /// （ResourceTableExcelBuilder / ResourceTableMarkdownBuilder），本类只收编与业务实体无关的
    /// 纯文本转换与 Markdown zip 打包逻辑，避免多个 Controller 各自复制一份。
    /// </summary>
    public static class ResourceTableExportHelper
    {
        /// <summary>文档类文本的网盘类型名称（与静态站点生成器 PanNames 同口径）</summary>
        private static readonly string[] PanNames = "夸克,阿里云,百度,UC,迅雷,123云盘,115,天翼,移动,磁力,光鸭".Split(',');

        /// <summary>网盘类型名称（非法/未知索引回退"网盘"）</summary>
        public static string PanTypeName(int? isType)
        {
            int i = isType ?? -1;
            return i >= 0 && i < PanNames.Length ? PanNames[i] : "网盘";
        }

        /// <summary>文件大小：单位 M（NULL/0 显示未知），>=1024 显示 G</summary>
        public static string FormatTableSize(int? size)
        {
            if (!size.HasValue || size.Value <= 0) return "未知";
            return size.Value >= 1024 ? (size.Value / 1024.0).ToString("0.##") + "G" : size.Value + "M";
        }

        /// <summary>
        /// 资源图片：取第一张，相对路径补前导斜杠，再按网站网址（web_address）拼成完整地址；
        /// 未配置外网地址时保留相对路径，不影响导出。
        /// </summary>
        public static string FirstTableImage(string raw, string webAddress)
        {
            string r = (raw ?? string.Empty).Trim();
            if (r.Length == 0) return string.Empty;
            string first = r.Split(new[] { ';', ',', '|' }, StringSplitOptions.RemoveEmptyEntries)
                           .Select(p => p.Trim()).FirstOrDefault() ?? string.Empty;
            if (first.Length == 0) return string.Empty;
            if (first.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                || first.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                return first;
            }
            if (!first.StartsWith("/"))
            {
                first = "/" + first;
            }
            string baseUrl = (webAddress ?? string.Empty).Trim().TrimEnd('/');
            if (baseUrl.Length == 0) return first;
            if (!baseUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                && !baseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                baseUrl = "https://" + baseUrl;
            }
            return baseUrl + first;
        }

        /// <summary>资源介绍：换行转空格，超长截断（Excel 单元格内展示用，保留前 300 字）</summary>
        public static string CleanTableIntro(string value)
        {
            string s = (value ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
            if (s.Length > 300) s = s.Substring(0, 300) + "…";
            return s;
        }

        /// <summary>过滤 Windows 非法文件名字符，其余字符保留（含中文），空结果回退 fallback。</summary>
        public static string SanitizeFileName(string name, string fallback = "download")
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder(name.Length);
            foreach (char c in name)
            {
                if (Array.IndexOf(invalid, c) >= 0) sb.Append('_');
                else sb.Append(c);
            }
            string r = sb.ToString().Trim().Trim('.');
            return r.Length > 0 ? r : (string.IsNullOrEmpty(fallback) ? "download" : fallback);
        }

        /// <summary>
        /// 生成 Md 导出 zip 包，包内含两个文件夹：
        /// 「Markdown格式/」：一个总 md（文件名固定为「资源分类汇总.md」）+ 每个有资源的分类一个 md 文件（无资源的分类不生成文件）；
        /// 「HTML格式(可支持上传到飞书)/」：与 md 一一对应的 html 文件（总 html + 每个有资源的分类一个 html），可直接作为 .html 上传到飞书或复制正文粘贴。
        /// 文件名由 ResourceTableMarkdownBuilder / ResourceTableHtmlBuilder 统一清洗，UTF-8（无 BOM）写入，避免 Windows 记事本打开乱码。
        /// </summary>
        public static byte[] BuildMarkdownZip(List<ResourceTableExcelBuilder.Sheet> sheets, List<string> columnKeys)
        {
            using (var ms = new MemoryStream())
            {
                using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    // 文件夹一：Markdown 格式
                    Dictionary<string, string> mdEntries = ResourceTableMarkdownBuilder.BuildEntries(sheets, columnKeys);
                    foreach (KeyValuePair<string, string> entry in mdEntries)
                    {
                        CreateTextEntry(archive, "Markdown格式/" + entry.Key, entry.Value);
                    }

                    // 文件夹二：HTML 格式（可支持上传到飞书）
                    Dictionary<string, string> htmlEntries = ResourceTableHtmlBuilder.BuildEntries(sheets, columnKeys);
                    foreach (KeyValuePair<string, string> entry in htmlEntries)
                    {
                        CreateTextEntry(archive, "HTML格式(可支持上传到飞书)/" + entry.Key, entry.Value);
                    }
                }
                ms.Flush();
                ms.Position = 0;
                return ms.ToArray();
            }
        }

        /// <summary>以 UTF-8（无 BOM）写入一个文本条目到 zip 归档</summary>
        private static void CreateTextEntry(ZipArchive archive, string entryName, string content)
        {
            ZipArchiveEntry zipEntry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
            byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(content ?? string.Empty);
            using (Stream stream = zipEntry.Open())
            {
                stream.Write(bytes, 0, bytes.Length);
            }
        }
    }
}