using Kaburen.Core.Stocks.Coach;
using Kaburen.Core.Stocks.Market;
using Kaburen.Core.Stocks.Missions;
using Kaburen.Core.Stocks.Review;
using Kaburen.Core.Stocks.Trading;

namespace Kaburen.Core.Stocks.Tests;

public class ReviewTests
{
    private static Trade Sold(int id, long cost, int price, params string[] reasons) => new()
    {
        Id = id, Code = "1101", Side = OrderSide.Sell, Shares = 100, Price = price, Cost = cost, BuyReasons = [.. reasons], Reasons = ["損切り"],
    };

    private static StocksGame GameWith(params Trade[] trades)
    {
        var game = StocksGame.Start(1_000_000, 1);
        game.Trading.Trades.AddRange(trades);
        return game;
    }

    [Fact]
    public void 成績は手で計算した値と同じ()
    {
        // 利益：+20,000、+10,000　損失：−10,000　引き分け：0
        var game = GameWith(
            Sold(1, 200_000, 2_200, "割安だと思った"),
            Sold(2, 200_000, 2_100, "割安だと思った", "ニュースを見て"),
            Sold(3, 200_000, 1_900, "ニュースを見て"),
            Sold(4, 200_000, 2_000, "なんとなく"));
        var p = Performance.Of(game);

        Assert.Equal(4, p.SoldCount);
        Assert.Equal(0.5, p.WinRate);
        Assert.Equal(20_000, p.TotalProfit);
        Assert.Equal(15_000, p.AverageProfit);
        Assert.Equal(10_000, p.AverageLoss);
        Assert.Equal(1.5, p.ProfitLossRatio);
        Assert.Equal(new ReasonResult("割安だと思った", 2, 2, 30_000), p.Reasons[0]);
        Assert.Contains(new ReasonResult("ニュースを見て", 2, 1, 0), p.Reasons);
    }

    [Fact]
    public void 最大の落ち込みは一番多かったときからの減り方()
    {
        var game = GameWith();
        game.Trading.AssetHistory = [1_000_000, 1_200_000, 900_000, 1_100_000, 1_000_000];
        game.Trading.IndexHistory = [2_000, 2_000, 2_000, 2_000, 2_200];

        var p = Performance.Of(game);
        Assert.Equal(0.25, p.MaxDrawdown, 10);
        Assert.Equal(0.1, p.IndexRate, 10);
        Assert.Equal(4, p.Days);
    }

    [Fact]
    public void 売買がなくても振り返りとアドバイスを出せる()
    {
        var game = GameWith();

        Assert.Equal(0, Performance.Of(game).WinRate);
        Assert.Contains(RuleCoach.ForReview(game), c => c.Title.Contains("まだ売った取引がありません"));
    }

    [Fact]
    public void コーチは売買の傾向に合わせて助言する()
    {
        var game = GameWith(Sold(1, 200_000, 2_050, "なんとなく"), Sold(2, 200_000, 1_600, "ニュースを見て"));
        var titles = RuleCoach.ForReview(game).Select(c => c.Title).ToList();

        Assert.Contains(titles, t => t.Contains("1回の損が、1回の利益より大きく"));
        Assert.Contains(titles, t => t.Contains("10%を超える損が1回"));
        Assert.Contains(titles, t => t.Contains("「なんとなく」で買った取引が1回"));
    }

    [Fact]
    public void コーチはすべての会社とすべての日にコメントできる()
    {
        var game = StocksGame.Start(1_000_000, 4);
        var cautions = new HashSet<string>();
        for (var i = 0; i < 80; i++)
        {
            game.AdvanceDay();
            foreach (var stock in game.Market.Stocks)
            {
                var comments = RuleCoach.ForStock(game, stock.Code);
                Assert.True(comments.Count >= 2);
                cautions.UnionWith(comments.Where(c => c.Tone == CoachTone.Caution).Select(c => c.Title));
            }
        }

        Assert.Contains("決算の発表が近づいています", cautions);
        Assert.Contains("噂が出ています", cautions);
        Assert.Contains("短い間に上がりすぎているかもしれません", cautions);
    }

    [Fact]
    public void 資金が1社に集まると割合で注意する()
    {
        // 初期資金が違っても、割合が同じなら同じ注意が出る
        foreach (var funds in new[] { 500_000L, 5_000_000L })
        {
            var game = StocksGame.Start(funds, 1);
            var shares = (int)(funds / 2 / 2_400);
            game.Trading.Holdings.Add(new Holding { Code = "1101", Shares = shares, Cost = shares * 2_400L, OpenedOn = game.Today });
            game.Cash -= shares * 2_400L;

            Assert.Contains(RuleCoach.ForStock(game, "1101"), c => c.Title.Contains("1社に資金が集まっています"));
            Assert.Contains(RuleCoach.ForReview(game), c => c.Title.Contains("あさぎり自動車に資金が集まっています"));
        }
    }

    [Fact]
    public void ミッションは11個で達成した後に条件が崩れても達成のまま()
    {
        Assert.Equal(11, MissionList.All.Count);
        Assert.Equal(11, MissionList.All.Select(m => m.Id).Distinct().Count());

        var game = StocksGame.Start(1_000_000, 1);
        Assert.Empty(MissionList.Update(game));
        Assert.Equal("company", MissionList.Next(game)!.Id);

        foreach (var code in new[] { "1301", "1501", "1701" })
        {
            game.Trading.Holdings.Add(new Holding { Code = code, Shares = 1, Cost = 1_000, OpenedOn = game.Today });
        }

        Assert.Equal(["spread"], MissionList.Update(game).Select(m => m.Id));
        game.Trading.Holdings.Clear();
        Assert.Empty(MissionList.Update(game));
        Assert.Contains("spread", game.Missions);
    }

    [Fact]
    public void 決算をまたいで持つと達成になる()
    {
        var game = StocksGame.Start(1_000_000, 1);
        // ほしぞら半導体の決算は、2027年2月8日（6日が土曜日のため）
        while (game.Today < new DateOnly(2027, 2, 8))
        {
            game.AdvanceDay();
        }

        game.Trading.Holdings.Add(new Holding { Code = "1201", Shares = 1, Cost = 6_800, OpenedOn = game.Today });
        MissionList.Update(game);
        Assert.False(game.Missions.Contains("earnings"));

        game.AdvanceDay();
        MissionList.Update(game);
        Assert.Contains("earnings", game.Missions);
    }

    [Fact]
    public void すべてのミッションを操作だけで達成できる()
    {
        var game = StocksGame.Start(10_000_000, 1);
        game.Marks.Add(MissionList.OpenedCompany);
        void Place(string code, OrderSide side, OrderType type, int shares, int price = 0, int stop = 0) => TradingDesk.Place(game, new Order
        {
            Code = code, Side = side, Type = type, Shares = shares, Price = price, StopLossPercent = stop,
            ValidUntil = type == OrderType.Market ? TradingDesk.ValidForDay(game.Today) : TradingDesk.LastValidDate(game.Today),
        });

        Place("1501", OrderSide.Buy, OrderType.Market, 5);
        Place("1301", OrderSide.Buy, OrderType.Market, 100, stop: 15);
        Place("1201", OrderSide.Buy, OrderType.Limit, 100, 7_000);
        Place("1701", OrderSide.Buy, OrderType.Limit, 100, 500);
        TradingDesk.Cancel(game, game.Trading.Orders[^1].Id);
        for (var i = 0; i < 40; i++)
        {
            foreach (var news in game.Market.News.Where(n => n.Date == game.Today))
            {
                news.Prediction = 1;
            }

            game.AdvanceDay();
            MissionList.Update(game);
        }

        Place("1501", OrderSide.Sell, OrderType.Market, 5);
        game.AdvanceDay();
        game.Trading.Trades.Last(t => t.Side == OrderSide.Sell).Review = "予定どおりに売れた";
        MissionList.Update(game);

        Assert.Null(MissionList.Next(game));
    }
}
