using System;
using System.Text.RegularExpressions;

namespace AggPanSearch.PanTool.Quark
{
    /// <summary>
    /// 描 述：从夸克分享链接中解析出的转存参数。
    /// 支持 https://pan.quark.cn/s/{pwd_id} 以及带 ?pwd=xxxx 提取码的形式。
    /// </summary>
    public sealed class QuarkShareLink
    {
        private static readonly Regex SharePattern = new Regex(
            @"^https?://(?:pan|drive)\.quark\.cn/s/(?<id>[A-Za-z0-9]+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PwdPattern = new Regex(
            @"[?&#]pwd=(?<pwd>[A-Za-z0-9]{1,8})",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>分享标识（链接 /s/ 后的部分）。</summary>
        public string PwdId { get; private set; } = string.Empty;

        /// <summary>提取码，无提取码时为空字符串。</summary>
        public string Passcode { get; private set; } = string.Empty;

        /// <summary>原始分享链接，用于判重与留档。</summary>
        public string RawUrl { get; private set; } = string.Empty;

        public static bool TryParse(string url, out QuarkShareLink link, out string error)
        {
            return TryParse(url, string.Empty, out link, out error);
        }

        /// <summary>
        /// 解析分享链接：URL 自带 ?pwd=xxxx 时优先使用链接中的提取码，
        /// 否则使用调用方传入的 fallbackPasscode（后台编辑弹窗里填写的「提取码」）。
        /// </summary>
        public static bool TryParse(string url, string fallbackPasscode, out QuarkShareLink link, out string error)
        {
            link = new QuarkShareLink();
            error = string.Empty;
            string text = (url ?? string.Empty).Trim();
            if (text.Length == 0)
            {
                error = "资源链接为空";
                return false;
            }

            Match match = SharePattern.Match(text);
            if (!match.Success)
            {
                error = "非夸克网盘分享链接（仅支持 pan.quark.cn/s/ 开头的地址）";
                return false;
            }

            Match pwd = PwdPattern.Match(text);
            link.PwdId = match.Groups["id"].Value;
            link.Passcode = pwd.Success
                ? pwd.Groups["pwd"].Value
                : (fallbackPasscode ?? string.Empty).Trim();
            link.RawUrl = text;
            return true;
        }
    }
}
