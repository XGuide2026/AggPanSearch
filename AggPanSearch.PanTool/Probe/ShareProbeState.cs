namespace AggPanSearch.PanTool.Probe;

/// <summary>网盘分享链接探测统一结果状态（夸克与其他家探测器共用）。</summary>
public enum ShareProbeState
{
    /// <summary>链接有效。</summary>
    Ok,
    /// <summary>链接失效（已删除 / 违规 / 过期等）。</summary>
    Bad,
    /// <summary>链接存在但需要提取码。</summary>
    Locked,
    /// <summary>无法确认（网络 / 解析失败或平台未给出明确结论）。</summary>
    Uncertain,
}
