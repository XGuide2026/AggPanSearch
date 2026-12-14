using System;

namespace AggPanSearch.PanTool.Common
{
    /// <summary>
    /// 描 述：PanTool 默认日志实现，输出到控制台标准输出 / 错误流。
    /// </summary>
    public sealed class DefaultPanToolLogger : IPanToolLogger
    {
        public void Info(object msg, Exception ex = null)
        {
            Console.WriteLine(Format(msg, ex));
        }

        public void Error(object msg, Exception ex = null)
        {
            Console.Error.WriteLine(Format(msg, ex));
        }

        public void Error(Exception ex)
        {
            Console.Error.WriteLine(Format(ex, null));
        }

        private static string Format(object msg, Exception ex)
        {
            string text = msg?.ToString() ?? string.Empty;
            return ex == null ? text : text + " | " + ex;
        }
    }
}
