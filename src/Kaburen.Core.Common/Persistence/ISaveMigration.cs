namespace Kaburen.Core.Common.Persistence;

/// <summary>
/// 保存データの形式を1つ新しい版に直す処理。
/// 形式を変えたときに作り、SaveDataService に渡す。
/// </summary>
public interface ISaveMigration
{
    /// <summary>直す前の版番号。直した後は、これに1を足した版になる。</summary>
    int FromVersion { get; }

    /// <summary>保存データの全体（キーと値）を直接書き換える。</summary>
    void Apply(IDictionary<string, string> data);
}
