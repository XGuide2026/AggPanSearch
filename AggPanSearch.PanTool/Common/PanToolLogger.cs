using System;

namespace AggPanSearch.PanTool.Common
{
    /// <summary>
    /// 描 述：PanTool 日志静态入口。
    /// 默认使用 <see cref="DefaultPanToolLogger"/>（输出到 Console）；
    /// 宿主可在应用启动时调用 <see cref="SetLogger"/> 替换为自己的实现（如对接 NLog）。
    /// </summary>
    public static class PanToolLogger
    {
        private static IPanToolLogger s_logger = new DefaultPanToolLogger();

        /// <summary>替换日志实现（幂等，可多次调用）。</summary>
        public static void SetLogger(IPanToolLogger logger)
        {
            if (logger != null)
            {
                s_logger = logger;
            }
        }

        public static void Info(object msg, Exception ex = null)
        {
            s_logger.Info(msg, ex);
        }

        public static void Error(object msg, Exception ex = null)
        {
            s_logger.Error(msg, ex);
        }

        public static void Error(Exception ex)
        {
            s_logger.Error(ex);
        }
    }
}
