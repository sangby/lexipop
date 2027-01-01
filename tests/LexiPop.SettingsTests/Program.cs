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

var malformedCurrentStrings = AppSettings.ParseJson("""
    {
      "ProviderId": 42,
      "ApiKey": { "unexpected": "value" },
      "Model": ["invalid"],
      "ThemeId": false,
      "HotkeyRecall": "Ctrl+Shift+R",
      "ShowSelectionButton": false,
      "SpeechRate": 3
    }
    """);
Require(malformedCurrentStrings.ProviderId == defaults.ProviderId &&
        malformedCurrentStrings.ApiKey == defaults.ApiKey &&
        malformedCurrentStrings.Model == defaults.Model &&
        malformedCurrentStrings.ThemeId == defaults.ThemeId &&
        malformedCurrentStrings.HotkeyRecall == "Ctrl+Shift+R" &&
        !malformedCurrentStrings.ShowSelectionButton &&
        malformedCurrentStrings.SpeechRate == 3,
    "错误类型的当前字符串字段导致其他有效设置丢失");

var directory = Path.Combine(Directory.GetCurrentDirectory(), ".tmp",
    "LexiPop-SettingsTests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
try
{
    var path = Path.Combine(directory, "settings.json");
    var temporaryPath = path + ".tmp";
    var toSave = new AppSettings { ApiKey = "fictional-key", Model = "first-model" };

    Require(AppSettings.TrySaveToPath(toSave, path) && File.Exists(path),
        "首次保存未生成设置文件");
    var original = File.ReadAllText(path);
    Require(!File.Exists(temporaryPath), "首次保存后遗留临时文件");

    // 模拟上次进程在写入中终止；启动清理不能改动已经提交的设置。
    File.WriteAllText(temporaryPath, "fictional-interrupted-key");
    AppSettings.CleanupStaleTemporaryFileAtPath(path);
    Require(!File.Exists(temporaryPath), "启动时没有清理遗留设置临时文件");
    Require(File.ReadAllText(path) == original, "清理遗留临时文件时修改了正式设置");
    AppSettings.CleanupStaleTemporaryFileAtPath(path);

    // 临时路径不可写时，旧文件必须仍然完整。
    Directory.CreateDirectory(temporaryPath);
    toSave.Model = "second-model";
    Require(!AppSettings.TrySaveToPath(toSave, path), "临时路径不可写时错误地报告保存成功");
    Require(File.ReadAllText(path) == original, "写入失败后旧设置被覆盖");
    Directory.Delete(temporaryPath);

    // 临时文件已写入但目标无法替换时，不能留下包含设置内容的临时副本。
    var blockedPath = Path.Combine(directory, "blocked-settings.json");
    Directory.CreateDirectory(blockedPath);
    Require(!AppSettings.TrySaveToPath(toSave, blockedPath), "目标不可替换时错误地报告保存成功");
    Require(!File.Exists(blockedPath + ".tmp"), "替换失败后遗留设置临时文件");
    Directory.Delete(blockedPath);

    Require(AppSettings.TrySaveToPath(toSave, path), "恢复写入后无法替换旧设置");
    var persisted = AppSettings.ParseJson(File.ReadAllText(path));
    Require(persisted.Model == "second-model" && persisted.ApiKey == "fictional-key",
        "替换后的设置内容不正确");
    Require(!File.Exists(temporaryPath), "替换旧设置后遗留临时文件");
}
finally
{
    Directory.Delete(directory, recursive: true);
}

Console.WriteLine("设置读取容错、迁移与保存检查通过。");

static void Require(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
