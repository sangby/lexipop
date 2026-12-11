using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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
    var oldGeneration = cache.Generation;
    cache.Clear();
    Require(!File.Exists(path) && !File.Exists(temporaryPath), "清除缓存后仍留有缓存文件");
    Require(!cache.TrySetIfCurrent("late", "旧模型结果", oldGeneration),
        "清除前发出的请求仍能写回缓存");
    Require(cache.Count == 0 && !File.Exists(path), "过期请求重新生成了缓存文件");

    Require(cache.TrySetIfCurrent("fresh", "新模型结果", cache.Generation),
        "清除后的新请求无法写入缓存");
    var afterNewRequest = new TranslationCache(path);
    Require(afterNewRequest.TryGet("fresh", out var fresh) && fresh == "新模型结果",
        "新请求结果未持久化");
    Require(!afterNewRequest.TryGet("late", out _), "过期请求结果被持久化");

    var oversizedPath = Path.Combine(directory, "oversized-cache.json");
    var oversizedEntries = new Dictionary<string, string>();
    for (var i = 0; i < 2005; i++)
    {
        var source = "source-" + i;
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)));
        oversizedEntries[key] = "translation-" + i;
    }
    File.WriteAllText(oversizedPath, JsonSerializer.Serialize(oversizedEntries));

    var bounded = new TranslationCache(oversizedPath);
    Require(bounded.Count == 2000, "启动时未限制超量缓存记录");
    Require(!bounded.TryGet("source-0", out _), "未丢弃最早的超量记录");
    Require(bounded.TryGet("source-5", out _), "误丢弃容量范围内的记录");
    Require(bounded.TryGet("source-2004", out _), "最新缓存记录未保留");

    bounded.Set("source-2004", "updated");
    Require(bounded.Count == 2000 && bounded.TryGet("source-5", out _),
        "覆盖已有记录时错误地淘汰了缓存");
    var persistedBounded = new TranslationCache(oversizedPath);
    Require(persistedBounded.Count == 2000 &&
            persistedBounded.TryGet("source-2004", out var updated) && updated == "updated",
        "覆盖已有记录后未持久化容量限制和新译文");
    Console.WriteLine("缓存完整性与容量限制检查通过。");
}
finally
{
    Directory.Delete(directory, recursive: true);
}

static void Require(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
