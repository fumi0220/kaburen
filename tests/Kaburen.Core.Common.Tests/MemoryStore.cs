using Kaburen.Core.Common.Persistence;

namespace Kaburen.Core.Common.Tests;

/// <summary>テスト用の保存場所。ブラウザの代わりにメモリに保存する。</summary>
internal sealed class MemoryStore : IKeyValueStore
{
    public Dictionary<string, string> Data { get; } = [];

    /// <summary>このキーに書き込むと失敗させる（容量不足のまね）。1回失敗したら元に戻る。</summary>
    public string? FailOnceOnKey { get; set; }

    public Task<string?> GetAsync(string key) => Task.FromResult(Data.GetValueOrDefault(key));

    public Task SetAsync(string key, string value)
    {
        if (key == FailOnceOnKey)
        {
            FailOnceOnKey = null;
            throw new IOException("容量不足");
        }

        Data[key] = value;
        return Task.CompletedTask;
    }

    public Task RemoveAsync(string key)
    {
        Data.Remove(key);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> GetKeysAsync() => Task.FromResult<IReadOnlyList<string>>(Data.Keys.ToList());
}
