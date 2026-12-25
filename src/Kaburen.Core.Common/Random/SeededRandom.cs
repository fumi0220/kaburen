namespace Kaburen.Core.Common.Random;

/// <summary>
/// 種（シード）を固定できる乱数。同じ種からは、いつも同じ順番で同じ値が出る。
/// </summary>
/// <remarks>
/// .NET 標準の System.Random は、.NET の版が変わると同じ種でも違う値になることがある。
/// 保存データの続きやテストの結果が変わらないよう、計算方法が決まっている
/// SplitMix64 という方式を自分で実装している（暗号には使えない）。
/// </remarks>
public sealed class SeededRandom(ulong state)
{
    /// <summary>現在の内部状態。保存しておくと、続きから同じ順番で再開できる。</summary>
    public ulong State { get; private set; } = state;

    /// <summary>64ビットの乱数を1つ作る。</summary>
    public ulong NextUInt64()
    {
        // unchecked：桁あふれをエラーにせず、あふれた分を捨てて計算する
        unchecked
        {
            State += 0x9E3779B97F4A7C15UL;
            var z = State;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }

    /// <summary>0以上1未満の小数を1つ作る。</summary>
    public double NextDouble() => (NextUInt64() >> 11) * (1.0 / (1UL << 53));

    /// <summary>min以上max未満の整数を1つ作る。</summary>
    public int NextInt(int min, int max)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(min, max);
        return (int)(min + (long)(NextDouble() * ((long)max - min)));
    }

    /// <summary>平均0・標準偏差1の正規分布に従う乱数を1つ作る（ボックス＝ミュラー法）。</summary>
    public double NextGaussian()
    {
        var u = 1.0 - NextDouble(); // 0 の対数を避けるため、0より大きい値にする
        var v = NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u)) * Math.Cos(2.0 * Math.PI * v);
    }

    /// <summary>一覧から1つ選ぶ。</summary>
    public T Pick<T>(IReadOnlyList<T> items) => items[NextInt(0, items.Count)];
}
