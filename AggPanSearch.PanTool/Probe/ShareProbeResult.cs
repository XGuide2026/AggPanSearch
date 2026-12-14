namespace AggPanSearch.PanTool.Probe;

/// <summary>网盘分享链接探测统一结果（百度/阿里/UC/天翼/123/迅雷/115 共用）。</summary>
public sealed class ShareProbeResult
{
    public ShareProbeState State { get; set; }

    public string Summary { get; set; } = string.Empty;

    /// <summary>有效三态：true=有效（含需提取码）、false=失效、null=不确定。</summary>
    public bool? Valid => State switch
    {
        ShareProbeState.Ok => true,
        ShareProbeState.Bad => false,
        ShareProbeState.Locked => true,
        _ => null,
    };
}
