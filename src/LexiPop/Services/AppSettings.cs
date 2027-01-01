using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LexiPop.Services;

/// <summary>
/// 本地配置：%LOCALAPPDATA%\LexiPop\settings.json
/// 环境变量 LEXIPOP_API_KEY 优先级高于配置文件。
/// </summary>
public sealed class AppSettings
{
    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        Converters = { new LenientStringConverter() }
    };

    public string ProviderId { get; set; } = "deepseek";
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "deepseek-flash";
    public string Endpoint { get; set; } = "https://api.deepseek.com/chat/completions";
    public string ModelListEndpoint { get; set; } = "https://api.deepseek.com/models";

    /// <summary>划词翻译的全局热键，格式如 "Ctrl+Alt+S"。</summary>
    public string HotkeyTranslate { get; set; } = "Ctrl+Alt+S";

    /// <summary>再次显示上次查询结果的全局热键。</summary>
    public string HotkeyRecall { get; set; } = "Ctrl+Alt+R";

    public bool EnableTranslation { get; set; } = true;

    /// <summary>拖选文字后是否显示鼠标旁的「译」按钮；全局热键始终可用。</summary>
    public bool ShowSelectionButton { get; set; } = true;

    /// <summary>查词成功后自动朗读英文原词；长句翻译不自动发音。</summary>
    public bool AutoPronounceWord { get; set; }

    public string SpeechEnglishVoice { get; set; } = "Microsoft Zira Desktop";

    public string SpeechChineseVoice { get; set; } = "Microsoft Huihui Desktop";

    /// <summary>语速，-10 到 10，0 为正常。</summary>
    public int SpeechRate { get; set; }

    /// <summary>内置主题 id 或 custom- 开头的 CSS 主题 id。</summary>
    public string ThemeId { get; set; } = "light";

    public static string DataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LexiPop");

    public static string FilePath => Path.Combine(DataDirectory, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                return ParseJson(File.ReadAllText(FilePath));
            }
        }
        catch
        {
            // 配置损坏时回落到默认值，不阻塞启动
        }

        return new AppSettings();
    }

    internal static AppSettings ParseJson(string json)
    {
        var settings = JsonSerializer.Deserialize<AppSettings>(json, ReadOptions) ?? new AppSettings();

        // 从旧版 DeepSeek 专用字段迁移；保存后只写入通用字段。
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (!root.TryGetProperty(nameof(ApiKey), out _) &&
            root.TryGetProperty("DeepSeekApiKey", out var key) &&
            key.ValueKind == JsonValueKind.String)
            settings.ApiKey = key.GetString() ?? string.Empty;
        if (!root.TryGetProperty(nameof(Model), out _) &&
            root.TryGetProperty("DeepSeekModel", out var model) &&
            model.ValueKind == JsonValueKind.String)
            settings.Model = model.GetString() ?? settings.Model;
        if (!root.TryGetProperty(nameof(Endpoint), out _) &&
            root.TryGetProperty("DeepSeekEndpoint", out var endpoint) &&
            endpoint.ValueKind == JsonValueKind.String)
            settings.Endpoint = endpoint.GetString() ?? settings.Endpoint;
        if (!root.TryGetProperty(nameof(ShowSelectionButton), out _) &&
            root.TryGetProperty("EnableSelectionPopup", out var oldPopup) &&
            oldPopup.ValueKind is JsonValueKind.True or JsonValueKind.False)
            settings.ShowSelectionButton = oldPopup.GetBoolean();

        // JSON null 可覆盖非空字符串属性的初始值；保留其余已成功读取的设置。
        var defaults = new AppSettings();
        settings.ProviderId ??= defaults.ProviderId;
        settings.ApiKey ??= defaults.ApiKey;
        settings.Model ??= defaults.Model;
        settings.Endpoint ??= defaults.Endpoint;
        settings.ModelListEndpoint ??= defaults.ModelListEndpoint;
        settings.HotkeyTranslate ??= defaults.HotkeyTranslate;
        settings.HotkeyRecall ??= defaults.HotkeyRecall;
        settings.SpeechEnglishVoice ??= defaults.SpeechEnglishVoice;
        settings.SpeechChineseVoice ??= defaults.SpeechChineseVoice;
        settings.ThemeId ??= defaults.ThemeId;
        return settings;
    }

    public static bool TrySave(AppSettings settings) => TrySaveToPath(settings, FilePath);

    /// <summary>仅在取得单实例锁后的启动阶段清理上次中断留下的设置副本。</summary>
    public static void CleanupStaleTemporaryFile() => CleanupStaleTemporaryFileAtPath(FilePath);

    internal static void CleanupStaleTemporaryFileAtPath(string path)
    {
        try
        {
            var temporaryPath = Path.GetFullPath(path) + ".tmp";
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
        catch
        {
            // 临时文件不可删除时仍使用已提交的设置，避免影响启动。
        }
    }

    /// <summary>允许隔离路径验证设置保存，不接触用户配置。</summary>
    internal static bool TrySaveToPath(AppSettings settings, string path)
    {
        string? temporaryPath = null;
        try
        {
            path = Path.GetFullPath(path);
            temporaryPath = path + ".tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(
                temporaryPath,
                JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
            if (File.Exists(path)) File.Replace(temporaryPath, path, null);
            else File.Move(temporaryPath, path);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            try
            {
                if (temporaryPath is not null && File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
            }
            catch
            {
                // 清理失败不影响已有设置；下次保存会覆盖同一路径的临时文件。
            }
        }
    }

    /// <summary>环境变量优先，其次配置文件。</summary>
    public string ResolveApiKey()
    {
        var generic = Environment.GetEnvironmentVariable("LEXIPOP_API_KEY");
        if (!string.IsNullOrWhiteSpace(generic)) return generic.Trim();

        // 兼容旧版 DeepSeek 环境变量。
        var fromEnvironment = Environment.GetEnvironmentVariable("LEXIPOP_DEEPSEEK_KEY");
        if (ProviderId == "deepseek" && !string.IsNullOrWhiteSpace(fromEnvironment))
            return fromEnvironment.Trim();
        return ApiKey.Trim();
    }

    private sealed class LenientStringConverter : JsonConverter<string>
    {
        public override bool HandleNull => true;

        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert,
            JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String) return reader.GetString();
            reader.Skip();
            return null;
        }

        public override void Write(Utf8JsonWriter writer, string value,
            JsonSerializerOptions options) => writer.WriteStringValue(value);
    }
}
