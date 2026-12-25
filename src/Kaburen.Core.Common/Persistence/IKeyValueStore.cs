namespace Kaburen.Core.Common.Persistence;

/// <summary>
/// 文字を「キー」と「値」の組で保存する場所。
/// 本番ではブラウザの localStorage、テストではメモリ上の代わりを使う。
/// </summary>
public interface IKeyValueStore
{
    Task<string?> GetAsync(string key);
    Task SetAsync(string key, string value);
    Task RemoveAsync(string key);
    Task<IReadOnlyList<string>> GetKeysAsync();
}
