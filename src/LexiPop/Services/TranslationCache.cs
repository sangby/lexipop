using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LexiPop.Services;

public readonly record struct TranslationCacheStatistics(int Count, long? FileBytes, string FilePath);

/// <summary>
/// 翻译缓存：内存 + 磁盘（%LOCALAPPDATA%\LexiPop\translation-cache.json）。
/// 以原文的 SHA-256 为 key，避免直接把长句当键。
/// </summary>
public sealed class TranslationCache
{
    private const int MaxEntries = 2000;

    private readonly string _path;
    private readonly Dictionary<string, string> _entries = new();
    private readonly object _lock = new();
    private long _generation;

    public TranslationCache() : this(Path.Combine(AppSettings.DataDirectory, "translation-cache.json"))
    {
    }

    /// <summary>允许在隔离路径验证缓存读写，不触碰用户的实际缓存。</summary>
    public TranslationCache(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = Path.GetFullPath(path);
        Load();
    }

    public int Count
    {
        get { lock (_lock) return _entries.Count; }
    }

    /// <summary>清除缓存时递增；用于阻止清除前发出的请求写回旧结果。</summary>
    public long Generation
    {
        get { lock (_lock) return _generation; }
    }

    public TranslationCacheStatistics GetStatistics()
    {
        lock (_lock)
        {
            try
            {
                return new TranslationCacheStatistics(_entries.Count, new FileInfo(_path).Length, _path);
            }
            catch (FileNotFoundException)
            {
                return new TranslationCacheStatistics(_entries.Count, 0, _path);
            }
            catch (DirectoryNotFoundException)
            {
                return new TranslationCacheStatistics(_entries.Count, 0, _path);
            }
            catch
            {
                return new TranslationCacheStatistics(_entries.Count, null, _path);
            }
        }
    }

    public bool TryGet(string source, out string translation)
    {
        lock (_lock)
        {
            if (_entries.TryGetValue(Key(source), out var value))
            {
                translation = value;
                return true;
            }
        }

        translation = string.Empty;
        return false;
    }

    public void Set(string source, string translation)
    {
        lock (_lock)
        {
            SetLocked(source, translation);
        }
    }

    /// <summary>仅当请求开始以来缓存未被清除时写入。</summary>
    public bool TrySetIfCurrent(string source, string translation, long generation)
    {
        lock (_lock)
        {
            if (_generation != generation) return false;
            SetLocked(source, translation);
            return true;
        }
    }

    public int Clear()
    {
        lock (_lock)
        {
            var count = _entries.Count;
            _generation++;
            _entries.Clear();

            try
            {
                if (File.Exists(_path)) File.Delete(_path);
            }
            catch
            {
                // 删除失败不影响内存缓存已清空
            }

            try
            {
                var temporaryPath = _path + ".tmp";
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            }
            catch
            {
                // 遗留临时文件不影响内存缓存已清空
            }

            return count;
        }
    }

    private static string Key(string source)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source.Trim())));

    private void SetLocked(string source, string translation)
    {
        var key = Key(source);
        if (!_entries.ContainsKey(key) && _entries.Count >= MaxEntries)
        {
            foreach (var oldKey in _entries.Keys.Take(MaxEntries / 2).ToList())
            {
                _entries.Remove(oldKey);
            }
        }

        _entries[key] = translation;
        SaveLocked();
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path)) return;

            var json = File.ReadAllText(_path);
            var loaded = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json);
            if (loaded is null) return;

            lock (_lock)
            {
                foreach (var pair in loaded.Where(pair => pair.Value.ValueKind == JsonValueKind.String)
                             .TakeLast(MaxEntries))
                {
                    if (pair.Value.GetString() is { } translation)
                        _entries[pair.Key] = translation;
                }
            }
        }
        catch
        {
            // 缓存损坏时直接忽略，重新积累
        }
    }

    private void SaveLocked()
    {
        var temporaryPath = _path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var json = JsonSerializer.Serialize(_entries);
            File.WriteAllText(temporaryPath, json);
            if (File.Exists(_path)) File.Replace(temporaryPath, _path, null);
            else File.Move(temporaryPath, _path);
        }
        catch
        {
            // 写盘失败不影响本次翻译结果
        }
        finally
        {
            try
            {
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            }
            catch
            {
                // 清理失败时下次写入会重新覆盖临时文件
            }
        }
    }
}
