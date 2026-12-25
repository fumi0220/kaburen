using Kaburen.Core.Common.Random;

namespace Kaburen.Core.Common.Tests;

public class SeededRandomTests
{
    [Fact]
    public void 種が0のときSplitMix64の公開されている値と一致する()
    {
        var random = new SeededRandom(0);

        Assert.Equal(0xE220A8397B1DCDAFUL, random.NextUInt64());
        Assert.Equal(0x6E789E6AA1B965F4UL, random.NextUInt64());
        Assert.Equal(0x06C45D188009454FUL, random.NextUInt64());
    }

    [Fact]
    public void 保存した状態から続きを再開できる()
    {
        var original = new SeededRandom(12345);
        original.NextDouble();
        var resumed = new SeededRandom(original.State);

        Assert.Equal(original.NextDouble(), resumed.NextDouble());
        Assert.Equal(original.NextInt(0, 1000), resumed.NextInt(0, 1000));
    }

    [Fact]
    public void 整数は指定した範囲に収まり端の値も出る()
    {
        var random = new SeededRandom(1);
        var values = Enumerable.Range(0, 1000).Select(_ => random.NextInt(-2, 3)).ToList();

        Assert.Equal(-2, values.Min());
        Assert.Equal(2, values.Max());
    }

    [Fact]
    public void 小数は0以上1未満で平均はおよそ半分になる()
    {
        var random = new SeededRandom(7);
        var values = Enumerable.Range(0, 10_000).Select(_ => random.NextDouble()).ToList();

        Assert.True(values.Min() >= 0 && values.Max() < 1);
        Assert.InRange(values.Average(), 0.48, 0.52);
    }
}
