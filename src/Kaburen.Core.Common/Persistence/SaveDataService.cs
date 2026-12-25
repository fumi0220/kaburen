using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Kaburen.Core.Common.Persistence;

/// <summary>保存データの確認結果。</summary>
public enum SaveDataStatus
{
    /// <summary>そのまま使える。</summary>
    Ready,

    /// <summary>このアプリより新しい版で保存されている（古い画面が開いているときなど）。</summary>
    TooNew,
}

/// <summary>保存データの読み書き、版番号の管理、書き出しと読み込みを行う。</summary>
public sealed class SaveDataService
{
    /// <summary>現在の保存形式の版番号。形式を変えたら1つ増やし、ISaveMigration を追加する。</summary>
    public const int LatestVersion = 1;

    /// <summary>読み込めるファイルの大きさの上限（文字数）。</summary>
    public const int MaxImportLength = 5_000_000;

    public const string KeyPrefix = "kaburen.";
    public const string VersionKey = "kaburen.version";

    /// <summary>壊れていて読めなかったデータを、消さずに残しておくときの目印。</summary>
    private const string BrokenSuffix = ".broken";

    private readonly IKeyValueStore _store;
    private readonly int _currentVersion;
    private readonly IReadOnlyList<ISaveMigration> _migrations;

    public SaveDataService(IKeyValueStore store) : this(store, LatestVersion, []) { }

    /// <summary>テストで版番号と移行の処理を差し替えられるようにしたコンストラクター。</summary>
    public SaveDataService(IKeyValueStore store, int currentVersion, IReadOnlyList<ISaveMigration> migrations)
    {
        _store = store;
        _currentVersion = currentVersion;
        _migrations = migrations;
    }

    /// <summary>起動時に呼ぶ。版番号を確認し、古い形式なら新しい形式に直す。</summary>
    public async Task<SaveDataStatus> PrepareAsync()
    {
        var data = await ReadAllAsync();
        if (!data.TryGetValue(VersionKey, out var text))
        {
            // 初めて使うとき
            await _store.SetAsync(VersionKey, VersionText(_currentVersion));
            return SaveDataStatus.Ready;
        }

        // 版番号が読めないときは、最初の版とみなす
        var version = int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var v) && v > 0 ? v : 1;
        if (version > _currentVersion)
        {
            return SaveDataStatus.TooNew;
        }

        if (version < _currentVersion)
        {
            Migrate(data, version);
            await ReplaceAllAsync(data);
        }

        return SaveDataStatus.Ready;
    }

    /// <summary>1つのデータを読む。ないとき、または壊れているときは null を返す。</summary>
    public async Task<T?> LoadAsync<T>(string key, JsonTypeInfo<T> type) where T : class
    {
        var json = await _store.GetAsync(key);
        if (json is null)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(json, type);
        }
        catch (JsonException)
        {
            // あとで原因を調べられるよう、別の名前で残してから「データなし」として扱う
            await _store.SetAsync(key + BrokenSuffix, json);
            return null;
        }
    }

    public Task SaveAsync<T>(string key, T value, JsonTypeInfo<T> type) where T : class =>
        _store.SetAsync(key, JsonSerializer.Serialize(value, type));

    public Task RemoveAsync(string key) => _store.RemoveAsync(key);

    /// <summary>すべての保存データを、1つのファイルにできる文字にする。</summary>
    public async Task<string> ExportAsync(DateTimeOffset now)
    {
        var data = await ReadAllAsync();
        data.Remove(VersionKey);

        var file = new ExportFile
        {
            App = ExportFile.AppName,
            Version = _currentVersion,
            ExportedAt = now,
            Data = data,
        };
        return JsonSerializer.Serialize(file, ExportJsonContext.Default.ExportFile);
    }

    /// <summary>
    /// 書き出したファイルの中身を確認する。この時点では、今の保存データを変更しない。
    /// </summary>
    /// <returns>確認できた中身と、読み込めない理由。理由が null なら問題なし。</returns>
    public (ExportFile? File, string? Error) ParseExport(string text)
    {
        const string notOurs = "かぶレンから書き出したファイルではないため、読み込めません。";

        if (text.Length > MaxImportLength)
        {
            return (null, "ファイルが大きすぎるため、読み込めません。");
        }

        ExportFile? file;
        try
        {
            file = JsonSerializer.Deserialize(text, ExportJsonContext.Default.ExportFile);
        }
        catch (JsonException)
        {
            return (null, notOurs);
        }

        if (file is null || file.App != ExportFile.AppName || file.Version < 1 || file.Data is null
            || file.Data.Any(d => !d.Key.StartsWith(KeyPrefix, StringComparison.Ordinal) || d.Value is null))
        {
            return (null, notOurs);
        }

        if (file.Version > _currentVersion)
        {
            return (null, "新しい版のかぶレンで書き出したファイルです。ページを再読み込みしてから、もう一度試してください。");
        }

        Migrate(file.Data, file.Version);
        file.Version = _currentVersion;
        return (file, null);
    }

    /// <summary>ParseExport で確認した中身で、今の保存データをすべて置き換える。</summary>
    public Task ApplyImportAsync(ExportFile file) => ReplaceAllAsync(new Dictionary<string, string>(file.Data));

    private void Migrate(IDictionary<string, string> data, int version)
    {
        for (; version < _currentVersion; version++)
        {
            var migration = _migrations.SingleOrDefault(m => m.FromVersion == version)
                ?? throw new InvalidOperationException($"版 {version} から移行する処理がありません。");
            migration.Apply(data);
        }
    }

    private async Task<Dictionary<string, string>> ReadAllAsync()
    {
        var data = new Dictionary<string, string>();
        foreach (var key in await _store.GetKeysAsync())
        {
            if (key.StartsWith(KeyPrefix, StringComparison.Ordinal)
                && !key.EndsWith(BrokenSuffix, StringComparison.Ordinal)
                && await _store.GetAsync(key) is { } value)
            {
                data[key] = value;
            }
        }

        return data;
    }

    private async Task ReplaceAllAsync(Dictionary<string, string> data)
    {
        var before = await ReadAllAsync();
        data[VersionKey] = VersionText(_currentVersion);

        try
        {
            await WriteAsync(before.Keys, data);
        }
        catch
        {
            // 容量不足などで途中まで書いたときは、元のデータに戻してからエラーを伝える
            await WriteAsync(data.Keys, before);
            throw;
        }
    }

    private async Task WriteAsync(IEnumerable<string> oldKeys, Dictionary<string, string> data)
    {
        foreach (var key in oldKeys.Where(k => !data.ContainsKey(k)).ToList())
        {
            await _store.RemoveAsync(key);
        }

        foreach (var (key, value) in data)
        {
            await _store.SetAsync(key, value);
        }
    }

    private static string VersionText(int version) => version.ToString(CultureInfo.InvariantCulture);
}
