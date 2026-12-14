using System.Text.Json;
using AggPanSearch.AI;

// 用途：不启动站点，直接按 appsettings 的 AiConfig 配置探测 AI 是否可用。
// 用法：dotnet run --project tools/AiProbe -- [appsettings.json 路径] [appsettings.Production.json 路径]
// 说明：Production 文件存在时其 AiConfig 同名项会覆盖基础配置，与 ASP.NET Core 的配置合并规则一致。
string configPath = args.Length > 0 ? args[0] : "AggPanSearch.Web/AggPanSearch.Web/appsettings.json";
if (!File.Exists(configPath))
{
    Console.WriteLine($"找不到配置文件：{Path.GetFullPath(configPath)}");
    return 2;
}

string productionPath = args.Length > 1
    ? args[1]
    : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(configPath)) ?? ".", "appsettings.Production.json");

Dictionary<string, string> aiConfig = ReadAiConfig(configPath);
int overlayCount = 0;
if (File.Exists(productionPath))
{
    foreach (KeyValuePair<string, string> pair in ReadAiConfig(productionPath))
    {
        aiConfig[pair.Key] = pair.Value;
        overlayCount++;
    }
}

string provider = GetValue(aiConfig, "Provider");
string baseUrl = GetValue(aiConfig, "BaseUrl");
string model = GetValue(aiConfig, "Model");
string key = GetValue(aiConfig, "ApiKey");
int timeoutSeconds = ParseInt(GetValue(aiConfig, "TimeoutSeconds"), 30);
int maxTokens = ParseInt(GetValue(aiConfig, "MaxTokens"), 600);

Console.WriteLine("[1] 配置读取");
Console.WriteLine($"    配置文件      = {Path.GetFullPath(configPath)}");
Console.WriteLine($"    Production 覆盖 = {(overlayCount == 0 ? "(未读到 Production 文件或其中无 AiConfig 项)" : $"{productionPath}（{overlayCount} 项）")}");
Console.WriteLine($"    Provider      = {(provider.Length == 0 ? "(空，回退 deepseek)" : provider)}");
Console.WriteLine($"    BaseUrl       = {(baseUrl.Length == 0 ? "(空，回退厂商默认)" : baseUrl)}");
Console.WriteLine($"    Model         = {(model.Length == 0 ? "(空，回退厂商默认)" : model)}");
Console.WriteLine($"    Timeout/MaxTok = {timeoutSeconds}s / {maxTokens}");
string preview = key.Length >= 10 ? key.Substring(0, 6) + "***" + key.Substring(key.Length - 4) : "(过短)";
Console.WriteLine($"    ApiKey        = 长度 {key.Length}，{preview}，含空白 {key.Any(char.IsWhiteSpace)}");

if (key.Length == 0)
{
    Console.WriteLine($"    ✗ 未读到 Key，请在 {Path.GetFileName(productionPath)} 的 AiConfig:ApiKey 中填写真实 Key");
    return 3;
}

IAiChatClient client;
try
{
    client = AiProviderRegistry.Create(new AiProviderOptions
    {
        ProviderKey = provider,
        BaseUrl = baseUrl,
        ApiKey = key,
        Model = model,
        TimeoutSeconds = timeoutSeconds,
        MaxTokens = maxTokens
    });
    Console.WriteLine($"    → 客户端就绪：provider={client.ProviderKey}，model={client.Model}");
}
catch (AiException ex)
{
    Console.WriteLine($"    ✗ [{ex.Kind}] {ex.Message}");
    return 4;
}

Console.WriteLine();
Console.WriteLine("[2] 模型探测 GET /models");
try
{
    if (client is IAiModelCatalog catalog)
    {
        IReadOnlyList<string> models = await catalog.ListModelsAsync();
        Console.WriteLine($"    可用模型 {models.Count} 个：{string.Join(", ", models)}");
    }
    else
    {
        Console.WriteLine("    当前客户端不支持模型列表探测");
    }
}
catch (AiException ex)
{
    Console.WriteLine($"    ✗ [{ex.Kind}] {ex.Message}（HTTP {ex.StatusCode}）");
}

Console.WriteLine();
Console.WriteLine("[3] 真实对话 POST /chat/completions");
try
{
    AiChatRequest request = AiChatRequest.FromPrompt(
        "你是网盘资源介绍文案助手。只输出一段中文介绍，不要标题、不要引号、不要任何解释。",
        "资源标题：三体 全集 4K HDR；分类：影视；分享信息：8 个文件，共 42.6 GB；文件清单：三体.S01E01.mkv、三体.S01E02.mkv、三体.S01E03.mkv、三体.S01E04.mkv、三体.S01E05.mkv、三体.S01E06.mkv、三体.S01E07.mkv、三体.S01E08.mkv");

    AiChatResponse response = await client.ChatAsync(request);
    string cleaned = AiTextCleaner.Clean(response.Content, 200);
    Console.WriteLine($"    ✓ 成功 model={response.Model} {response.Usage} 耗时={response.ElapsedMs}ms");
    Console.WriteLine("    ---- 原始正文 ----");
    Console.WriteLine("    " + response.Content.Replace("\n", "\n    "));
    Console.WriteLine("    ---- 清洗后 ----");
    Console.WriteLine("    " + cleaned.Replace("\n", "\n    "));
    Console.WriteLine($"    清洗后字数：{cleaned.Length}");
}
catch (AiException ex)
{
    Console.WriteLine($"    ✗ [{ex.Kind}] {ex.Message}（HTTP {ex.StatusCode}）");
    return 5;
}

return 0;

// 读取配置文件里 AiConfig 节的标量项；文件不存在或节点缺失时返回空字典。
static Dictionary<string, string> ReadAiConfig(string path)
{
    Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    JsonDocumentOptions options = new JsonDocumentOptions
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path), options);
    if (document.RootElement.ValueKind != JsonValueKind.Object)
    {
        return result;
    }

    foreach (JsonProperty property in document.RootElement.EnumerateObject())
    {
        if (!string.Equals(property.Name, "AiConfig", StringComparison.OrdinalIgnoreCase))
        {
            continue;
        }
        if (property.Value.ValueKind != JsonValueKind.Object)
        {
            continue;
        }

        foreach (JsonProperty item in property.Value.EnumerateObject())
        {
            result[item.Name] = item.Value.ValueKind switch
            {
                JsonValueKind.String => item.Value.GetString() ?? string.Empty,
                JsonValueKind.Null => string.Empty,
                JsonValueKind.Number => item.Value.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => item.Value.GetRawText()
            };
        }
    }

    return result;
}

static string GetValue(Dictionary<string, string> config, string key)
{
    return config.TryGetValue(key, out string value) ? (value ?? string.Empty).Trim() : string.Empty;
}

static int ParseInt(string text, int defaultValue)
{
    return int.TryParse((text ?? string.Empty).Trim(), out int value) && value > 0 ? value : defaultValue;
}
