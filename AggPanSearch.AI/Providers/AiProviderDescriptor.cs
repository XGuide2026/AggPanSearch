namespace AggPanSearch.AI;

/// <summary>
/// 厂商描述符：把「地址、默认模型」收敛到一处。
/// 业务层不出现任何厂商字面量，全部从这里取；新增厂商只加一条描述。
/// </summary>
/// <param name="Key">厂商标识，对应配置项 AiConfig:Provider。</param>
/// <param name="DisplayName">展示名称，用于提示文案。</param>
/// <param name="Protocol">协议族。</param>
/// <param name="DefaultBaseUrl">默认接口根地址。</param>
/// <param name="DefaultModel">默认模型名。</param>
public sealed record AiProviderDescriptor(
    string Key,
    string DisplayName,
    AiProtocol Protocol,
    string DefaultBaseUrl,
    string DefaultModel);
