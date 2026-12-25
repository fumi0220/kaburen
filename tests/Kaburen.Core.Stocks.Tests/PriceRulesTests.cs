using Kaburen.Core.Stocks.Market;

namespace Kaburen.Core.Stocks.Tests;

public class PriceRulesTests
{
    // 期待値は、東京証券取引所の「呼値の単位（その他の銘柄）」と「制限値幅」の表の値
    [Theory]
    [InlineData(1_000, 1)]
    [InlineData(3_000, 1)]
    [InlineData(3_005, 5)]
    [InlineData(5_000, 5)]
    [InlineData(5_010, 10)]
    [InlineData(30_000, 10)]
    [InlineData(30_050, 50)]
    public void 値段の刻みは東証の表と同じ(int price, int tick)
    {
        Assert.Equal(tick, PriceRules.TickSize(price));
    }

    [Theory]
    [InlineData(99, 30)]
    [InlineData(100, 50)]
    [InlineData(499, 80)]
    [InlineData(500, 100)]
    [InlineData(999, 150)]
    [InlineData(1_000, 300)]
    [InlineData(2_999, 500)]
    [InlineData(3_000, 700)]
    [InlineData(6_800, 1_000)]
    public void 制限値幅は東証の表と同じ(int basePrice, int width)
    {
        Assert.Equal(width, PriceRules.LimitWidth(basePrice));
    }

    [Fact]
    public void 一日に動ける範囲は刻みに合わせる()
    {
        Assert.Equal((1_900, 2_900), PriceRules.DailyRange(2_400));
        // 2,800円の上限 3,300円は5円刻み。2,803円なら 3,303円 → 3,300円
        Assert.Equal((2_303, 3_300), PriceRules.DailyRange(2_803));
        Assert.Equal((1, 50), PriceRules.DailyRange(20));
    }

    [Fact]
    public void 値段をいちばん近い刻みに合わせる()
    {
        Assert.Equal(3_005, PriceRules.Round(3_004));
        Assert.Equal(6_810, PriceRules.Round(6_806));
        Assert.True(PriceRules.IsOnTick(6_810));
        Assert.False(PriceRules.IsOnTick(6_805));
    }
}
