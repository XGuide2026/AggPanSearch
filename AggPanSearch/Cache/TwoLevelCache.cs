using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using System.Threading;

namespace AggPanSearch.Cache;

/// <summary>
/// 两级缓存：内存（设置条目上限，超出淘汰最旧）+ 磁盘（JSON 持久化）。
/// 对应 Go 项目二级缓存（memory + disk）的设计思路。
/// </summary>
/// <typeparam name="T">缓存值类型</typeparam>
public sealed class TwoLevelCache<T> : IDisposable
{
    private readonly int _memoryMaxEntries;
    private readonly bool _diskEnabled;
    private readonly string _diskDir;

    private readonly ConcurrentDictionary<string, Entry> _memory = new();
    private readonly ReaderWriterLockSlim _lock = new();

    private sealed class Entry
    {
        public T? Value { get; set; }
        public DateTime ExpiresAtUtc { get; set; }
        public bool LoadedFromDisk { get; set; }
    }

    /// <summary>
    /// 初始化两级缓存。
    /// </summary>
    /// <param name="memoryMaxEntries">内存条目上限（超限时按过期时间淘汰最旧条目）</param>
    /// <param name="diskEnabled">是否启用磁盘缓存</param>
    /// <param name="diskDir">磁盘缓存目录（diskEnabled 时必填）</param>
    public TwoLevelCache(int memoryMaxEntries, bool diskEnabled, string? diskDir)
    {
        _memoryMaxEntries = Math.Max(1, memoryMaxEntries);
        _diskEnabled = diskEnabled;
        _diskDir = diskDir ?? string.Empty;

        if (_diskEnabled)
        {
            try
            {
                Directory.CreateDirectory(_diskDir);
            }
            catch
            {
                // 磁盘不可写时降级为纯内存缓存
                _diskEnabled = false;
            }
        }
    }

    /// <summary>
    /// 尝试读取缓存（先内存后磁盘）。
    /// </summary>
    public bool TryGet(string key, out T? value)
    {
        value = default;
        if (string.IsNullOrEmpty(key))
        {
            return false;
        }

        _lock.EnterReadLock();
        try
        {
            if (_memory.TryGetValue(key, out Entry? entry))
            {
                if (IsExpired(entry))
                {
                    _memory.TryRemove(key, out _);
                    return false;
                }
                value = entry.Value;
                return true;
            }
        }
        finally
        {
            _lock.ExitReadLock();
        }

        if (!_diskEnabled)
        {
            return false;
        }

        var path = GetDiskPath(key);
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            if (TryReadDisk(path, out value))
            {
                if (IsDiskExpired(path))
                {
                    TryDeleteDisk(path);
                    return false;
                }
                // 写回内存，避免连续磁盘读取
                _lock.EnterWriteLock();
                try
                {
                    _memory[key] = new Entry { Value = value, ExpiresAtUtc = GetExpiresAt(path), LoadedFromDisk = true };
                    EvictIfNeededLocked();
                }
                finally
                {
                    _lock.ExitWriteLock();
                }
                return true;
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 写入缓存（内存 + 磁盘）。
    /// </summary>
    public void Set(string key, T value, TimeSpan timeout)
    {
        if (string.IsNullOrEmpty(key))
        {
            return;
        }
        var expiresAtUtc = DateTime.UtcNow.Add(timeout);

        _lock.EnterWriteLock();
        try
        {
            Entry entry = new Entry { Value = value, ExpiresAtUtc = expiresAtUtc };
            _memory.AddOrUpdate(key, entry, (_, __) => entry);
            EvictIfNeededLocked();
        }
        finally
        {
            _lock.ExitWriteLock();
        }

        if (_diskEnabled)
        {
            WriteDisk(key, value, expiresAtUtc);
        }
    }

    /// <summary>
    /// 清空缓存（内存 + 磁盘文件）。
    /// </summary>
    public void Clear()
    {
        _lock.EnterWriteLock();
        try
        {
            _memory.Clear();
        }
        finally
        {
            _lock.ExitWriteLock();
        }

        if (!_diskEnabled || string.IsNullOrEmpty(_diskDir))
        {
            return;
        }

        try
        {
            foreach (string file in Directory.GetFiles(_diskDir, "*.json"))
            {
                TryDeleteDisk(file);
            }
        }
        catch
        {
            // 忽略清理失败
        }
    }

    /// <summary>移除指定 key 的缓存。</summary>
    public void Remove(string key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return;
        }
        _lock.EnterWriteLock();
        try
        {
            _memory.TryRemove(key, out _);
        }
        finally
        {
            _lock.ExitWriteLock();
        }
        if (_diskEnabled)
        {
            foreach (string file in Directory.GetFiles(GetDiskDirSafe(), "*.json"))
            {
                if (Path.GetFileNameWithoutExtension(file) == key)
                {
                    TryDeleteDisk(file);
                    break;
                }
            }
        }
    }

    private static bool IsExpired(Entry entry) => DateTime.UtcNow >= entry.ExpiresAtUtc;

    private void EvictIfNeededLocked()
    {
        if (_memory.Count <= _memoryMaxEntries)
        {
            return;
        }
        var overflow = _memory.Count - _memoryMaxEntries;
        foreach (var kv in _memory.OrderBy(kv => kv.Value.ExpiresAtUtc).Take(overflow))
        {
            if (_memory.TryRemove(kv.Key, out _))
            {
                // 只淘汰内存，不删磁盘（磁盘有独立 TTL）
            }
        }
    }

    #region 磁盘
    private string GetDiskDirSafe() => string.IsNullOrEmpty(_diskDir) ? Path.GetTempPath() : _diskDir;

    private string GetDiskPath(string key) => Path.Combine(GetDiskDirSafe(), key + ".json");

    private string GetMetaPath(string path) => path + ".meta";

    private void WriteDisk(string key, T value, DateTime expiresAtUtc)
    {
        var path = GetDiskPath(key);
        var metaPath = GetMetaPath(path);
        try
        {
            string json = JsonSerializer.Serialize(value);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, path, overwrite: true);
            File.WriteAllText(metaPath, JsonSerializer.Serialize(new DiskMeta { ExpiresAtUtc = expiresAtUtc }));
        }
        catch
        {
            // 磁盘写失败时忽略（内存缓存仍可用）
        }
    }

    private bool TryReadDisk(string path, out T? value)
    {
        value = default;
        try
        {
            string json = File.ReadAllText(path);
            value = JsonSerializer.Deserialize<T>(json);
            return true;
        }
        catch
        {
            TryDeleteDisk(path);
            return false;
        }
    }

    private static bool IsDiskExpired(string path)
    {
        var metaPath = path + ".meta";
        if (!File.Exists(metaPath))
        {
            return false;
        }
        try
        {
            var meta = JsonSerializer.Deserialize<DiskMeta>(File.ReadAllText(metaPath));
            return meta is not null && DateTime.UtcNow >= meta.ExpiresAtUtc;
        }
        catch
        {
            return false;
        }
    }

    private static DateTime GetExpiresAt(string path)
    {
        var metaPath = path + ".meta";
        try
        {
            if (File.Exists(metaPath))
            {
                var meta = JsonSerializer.Deserialize<DiskMeta>(File.ReadAllText(metaPath));
                if (meta is not null)
                {
                    return meta.ExpiresAtUtc;
                }
            }
        }
        catch
        {
            // 按无过期处理
        }
        return DateTime.MaxValue;
    }

    private static void TryDeleteDisk(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
            var meta = path + ".meta";
            if (File.Exists(meta))
            {
                File.Delete(meta);
            }
        }
        catch
        {
            // 忽略删除失败
        }
    }

    private sealed class DiskMeta
    {
        public DateTime ExpiresAtUtc { get; set; }
    }
    #endregion

    public void Dispose()
    {
        _lock.Dispose();
    }
}