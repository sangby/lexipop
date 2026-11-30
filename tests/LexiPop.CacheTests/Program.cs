using LexiPop.Services;

var directory = Path.Combine(Directory.GetCurrentDirectory(), ".tmp",
    "LexiPop-CacheTests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);

try
{
    var path = Path.Combine(directory, "translation-cache.json");
    var temporaryPath = path + ".tmp";
    var cache = new TranslationCache(path);
    cache.Set("hello", "你好");
    Require(File.Exists(path), "首次保存没有生成缓存文件");
    Require(new TranslationCache(path).TryGet("hello", out var first) && first == "你好",
        "首次保存后无法重新读取缓存");

    // 模拟临时路径不可写：写盘失败不能覆盖已有的完整缓存。
    Directory.CreateDirectory(temporaryPath);
    cache.Set("world", "世界");
    var afterFailedSave = new TranslationCache(path);
    Require(afterFailedSave.TryGet("hello", out _), "写盘失败损坏了原有缓存");
    Require(!afterFailedSave.TryGet("world", out _), "写盘失败却错误地报告新记录已落盘");
    Directory.Delete(temporaryPath);

    cache.Set("again", "再次");
    var afterRecovery = new TranslationCache(path);
    Require(afterRecovery.TryGet("world", out var second) && second == "世界",
        "恢复写入后未保存内存中待落盘的记录");
    Require(!File.Exists(temporaryPath), "成功替换后遗留临时文件");

    File.WriteAllText(temporaryPath, "stale");
    cache.Clear();
    Require(!File.Exists(path) && !File.Exists(temporaryPath), "清除缓存后仍留有缓存文件");
    Console.WriteLine("缓存完整性检查通过。");
}
finally
{
    Directory.Delete(directory, recursive: true);
}

static void Require(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
