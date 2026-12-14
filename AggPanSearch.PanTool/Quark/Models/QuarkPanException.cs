using System;

namespace AggPanSearch.PanTool.Quark
{
    /// <summary>
    /// 描 述：夸克云盘接口异常。
    /// Code 为夸克返回的业务码（0 表示网络/解析层错误）；
    /// CookieInvalid 为 true 表示登录态失效，调用方应中止整批任务并提示更新 Cookie。
    /// </summary>
    public sealed class QuarkPanException : Exception
    {
        /// <summary>夸克"未登录/登录态失效"业务码。</summary>
        public const int CodeCookieInvalid = 31001;

        public QuarkPanException(int code, string message, bool cookieInvalid = false)
            : base(message)
        {
            Code = code;
            CookieInvalid = cookieInvalid;
        }

        public int Code { get; }

        public bool CookieInvalid { get; }
    }
}
