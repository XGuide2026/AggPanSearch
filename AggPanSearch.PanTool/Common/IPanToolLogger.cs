using System;

namespace AggPanSearch.PanTool.Common
{
    /// <summary>
    /// 描 述：PanTool 网盘工具库的日志抽象。
    /// 类库不绑定宿主日志框架，宿主通过 <see cref="PanToolLogger.SetLogger"/> 注入实现；
    /// 未注入时使用默认控制台输出（<see cref="DefaultPanToolLogger"/>）。
    /// </summary>
    public interface IPanToolLogger
    {
        /// <summary>写一条普通日志。</summary>
        void Info(object msg, Exception ex = null);

        /// <summary>写一条错误日志（可带异常对象）。</summary>
        void Error(object msg, Exception ex = null);

        /// <summary>写一条仅含异常的错误日志。</summary>
        void Error(Exception ex);
    }
}
