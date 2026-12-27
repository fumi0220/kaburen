using System.Text.Json;
using Kaburen.Core.Stocks.Replay;
using Kaburen.Core.Stocks.Trading;

namespace Kaburen.Core.Stocks.Tests;

public class ReplayGameTests
{
    /// <summary>毎日1円ずつ上がる株価。始値は前日の終値と同じ。</summary>
    private static PastPrices Rising(int days = 140, int first = 1_000)
    {
        var numbers = Enumerable.Range(0, days).ToList();
        return new PastPrices
        {
            Code = "9999", Name = "テスト社", Days = numbers.Select(i => new DateOnly(2025, 1, 1).AddDays(i)).ToList(),
            Open = numbers.Select(i => first + i - 1).ToList(), Close = numbers.Select(i => first + i).ToList(),
            High = numbers.Select(i => first + i + 2).ToList(), Low = numbers.Select(i => first + i - 3).ToList(),
            Volume = numbers.Select(_ => 100).ToList(),
        };
    }

    private static ReplayGame Start() => ReplayGame.Start(Rising(), false, _ => 0)!;

    [Fact]
    public void 日数が足りなければ始められず期間は範囲の中から選ぶ()
    {
        Assert.True(ReplayGame.Start(Rising(139), false, _ => 0) is null);
        var limit = 0;
        var game = ReplayGame.Start(Rising(200), true, n => { limit = n; return n - 1; })!;
        Assert.Equal(61, limit);
        Assert.Equal(140, game.Prices.Days.Count);
        Assert.Equal(1_199, game.Prices.Close[^1]);
        Assert.Equal(60, game.DaysLeft);
    }

    [Fact]
    public void 先の値動きはチャートに渡さない()
    {
        var game = Start();
        var (market, stock) = game.Visible();
        Assert.Equal(80, stock.Close.Count);
        Assert.Equal(80, stock.Base.Count);
        Assert.Equal(80, market.Days.Count);
        Assert.Equal(1_079, stock.Last);
        game.Advance();
        Assert.Equal(1_080, game.Visible().Stock.Last);
    }

    [Fact]
    public void 注文は次の日の始値で約定し損益が合う()
    {
        var game = Start();
        game.Place(OrderSide.Buy, 100);
        Assert.Equal(0, game.Shares);
        game.Advance();   // 始値1,079円、終値1,080円
        Assert.Equal(1_000_000 - 107_900, game.Cash);
        Assert.Equal(1_000_100, game.Assets);
        for (var i = 0; i < 10; i++)
        {
            game.Advance();
        }

        game.Place(OrderSide.Sell, 40);
        game.Advance();   // 始値1,090円
        Assert.Equal(60, game.Shares);
        Assert.Equal(40 * (1_090 - 1_079), (int)game.Trades[^1].Profit);
        Assert.Equal(1_079.0, game.AveragePrice!.Value);
    }

    [Fact]
    public void できない注文は断り始値が上がったら買える分だけ買う()
    {
        var game = Start();
        Assert.Contains("926株まで", game.Check(OrderSide.Buy, 927)!);
        Assert.Contains("0株", game.Check(OrderSide.Sell, 1)!);
        Assert.Contains("株数", game.Check(OrderSide.Buy, 0)!);
        game.Place(OrderSide.Buy, 926);
        game.Prices.Open[game.Today + 1] = 1_100;
        game.Advance();
        Assert.Equal(909, game.Shares);
        Assert.InRange(game.Cash, 0, 1_099);
    }

    [Fact]
    public void 最後の日で終わり途中の保存から続けられる()
    {
        var game = Start();
        game.Place(OrderSide.Buy, 5);
        var json = JsonSerializer.Serialize(game, ReplayJsonContext.Default.ReplayGame);
        game = JsonSerializer.Deserialize(json, ReplayJsonContext.Default.ReplayGame)!;
        Assert.True(game.IsUsable);
        for (var i = 0; i < 100; i++)
        {
            game.Advance();
        }

        Assert.True(game.IsFinished);
        Assert.Equal(5, game.Shares);
        Assert.Equal(1_139, game.Last);
        Assert.Contains("終わって", game.Check(OrderSide.Sell, 5)!);
    }
}
