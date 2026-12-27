using LexiPop.Services;

var defaults = new AppSettings();
var settings = AppSettings.ParseJson("""
    {
      "ProviderId": null,
      "ApiKey": null,
      "Model": null,
      "Endpoint": null,
      "ModelListEndpoint": null,
      "HotkeyTranslate": null,
      "HotkeyRecall": null,
      "SpeechEnglishVoice": null,
      "SpeechChineseVoice": null,
      "ThemeId": null,
      "EnableTranslation": false,
      "ShowSelectionButton": false,
      "SpeechRate": 3
    }
    """);

Require(settings.ProviderId == defaults.ProviderId &&
        settings.ApiKey == defaults.ApiKey &&
        settings.Model == defaults.Model &&
        settings.Endpoint == defaults.Endpoint &&
        settings.ModelListEndpoint == defaults.ModelListEndpoint &&
        settings.HotkeyTranslate == defaults.HotkeyTranslate &&
        settings.HotkeyRecall == defaults.HotkeyRecall &&
        settings.SpeechEnglishVoice == defaults.SpeechEnglishVoice &&
        settings.SpeechChineseVoice == defaults.SpeechChineseVoice &&
        settings.ThemeId == defaults.ThemeId,
    "null 字符串设置未回落到默认值");
Require(!settings.EnableTranslation && !settings.ShowSelectionButton && settings.SpeechRate == 3,
    "修复 null 字段时丢失了其他有效设置");

var migrated = AppSettings.ParseJson("""
    {
      "DeepSeekApiKey": "fictional-key",
      "DeepSeekModel": "fictional-model",
      "DeepSeekEndpoint": "https://example.invalid/chat",
      "ThemeId": null
    }
    """);
Require(migrated.ApiKey == "fictional-key" &&
        migrated.Model == "fictional-model" &&
        migrated.Endpoint == "https://example.invalid/chat" &&
        migrated.ThemeId == defaults.ThemeId,
    "兼容旧设置时未保留迁移结果或默认主题");

var malformedLegacy = AppSettings.ParseJson("""
    {
      "DeepSeekApiKey": 42,
      "DeepSeekModel": { "id": "invalid" },
      "DeepSeekEndpoint": ["invalid"],
      "HotkeyTranslate": "Ctrl+Shift+T",
      "EnableTranslation": false
    }
    """);
Require(malformedLegacy.ApiKey == defaults.ApiKey &&
        malformedLegacy.Model == defaults.Model &&
        malformedLegacy.Endpoint == defaults.Endpoint &&
        malformedLegacy.HotkeyTranslate == "Ctrl+Shift+T" &&
        !malformedLegacy.EnableTranslation,
    "错误类型的旧字段导致有效设置丢失");

Console.WriteLine("设置空值恢复与旧字段迁移检查通过。");

static void Require(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
