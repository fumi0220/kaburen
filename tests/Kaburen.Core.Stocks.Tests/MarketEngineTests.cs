using System.Text.Json;
using Kaburen.Core.Common.Random;
using Kaburen.Core.Stocks.Data;
using Kaburen.Core.Stocks.Market;

namespace Kaburen.Core.Stocks.Tests;

public class MarketEngineTests
{
    private static readonly DateOnly Today = new(2027, 1, 4);

    [Fact]
    public void 始める日の株価は会社の設定と同じで過去の株価も揃っている()
    {
        var market = MarketEngine.Create(new SeededRandom(1), Today);

        Assert.Equal(MarketEngine.HistoryDays + 1, market.Days.Count);
        Assert.Equal(Today, market.Days[^1]);
        Assert.All(Companies.All, c =>
        {
            var stock = market.Find(c.Code)!;
            Assert.Equal(c.Price, stock.Last);
            Assert.Equal(market.Days.Count, stock.Volume.Count);
        });
    }

    [Fact]
    public void 同じ種なら同じ展開になり種が違えば変わる()
    {
        Assert.Equal(Play(5, 30), Play(5, 30));
        Assert.NotEqual(Play(5, 30), Play(6, 30));

        static string Play(ulong seed, int days)
        {
            var game = StocksGame.Start(1_000_000, seed);
            for (var i = 0; i < days; i++)
            {
                game.AdvanceDay();
            }

            return JsonSerializer.Serialize(game, StocksJsonContext.Default.StocksGame);
        }
    }

    [Fact]
    public void 途中で保存して読み直しても続きの展開は変わらない()
    {
        var game = StocksGame.Start(1_000_000, 9);
        var copy = JsonSerializer.Deserialize(
            JsonSerializer.Serialize(game, StocksJsonContext.Default.StocksGame), StocksJsonContext.Default.StocksGame)!;
        for (var i = 0; i < 20; i++)
        {
            game.AdvanceDay();
            copy.AdvanceDay();
        }

        Assert.Equal(game.Market.Stocks.Select(s => s.Last), copy.Market.Stocks.Select(s => s.Last));
    }

    [Fact]
    public void 五百日進めても株価はルールの範囲に収まり保存データは大きくなりすぎない()
    {
        for (ulong seed = 1; seed <= 4; seed++)
        {
            var game = StocksGame.Start(1_000_000, seed);
            for (var day = 0; day < 500; day++)
            {
                game.AdvanceDay();
                foreach (var s in game.Market.Stocks)
                {
                    var (low, high) = PriceRules.DailyRange(s.Base[^1]);
                    Assert.InRange(s.Low[^1], low, high);
                    Assert.InRange(s.High[^1], low, high);
                    Assert.InRange(s.Open[^1], s.Low[^1], s.High[^1]);
                    Assert.InRange(s.Last, s.Low[^1], s.High[^1]);
                    Assert.True(PriceRules.IsOnTick(s.Last));
                }
            }

            Assert.True(game.IsValid());
            Assert.Equal(MarketState.MaxDays, game.Market.Days.Count);
            // localStorage に入る量（約500万文字）より十分に小さいこと
            Assert.True(JsonSerializer.Serialize(game, StocksJsonContext.Default.StocksGame).Length < 1_500_000);
        }
    }

    [Fact]
    public void 配当落ち日の基準値段は前日の終値から配当を引いた値段()
    {
        var game = StocksGame.Start(1_000_000, 3);
        while (game.Today < new DateOnly(2027, 3, 30))
        {
            game.AdvanceDay();
        }

        var stock = game.Market.Find("1101")!;
        Assert.Equal(stock.Close[^2] - 42, stock.Base[^1]);
    }

    [Fact]
    public void 続きやすい材料は続き一時的な材料は戻りやすい()
    {
        // たくさんの展開で平均すると、ニュースの種類ごとの違いが表れる
        double business = 0, temporary = 0;
        int businessCount = 0, temporaryCount = 0;
        for (ulong seed = 1; seed <= 30; seed++)
        {
            var game = StocksGame.Start(1_000_000, seed);
            var first = game.Market.Days.Count;
            for (var i = 0; i < 120; i++)
            {
                game.AdvanceDay();
            }

            foreach (var news in game.Market.News.Where(n => n.Kind is NewsKind.Business or NewsKind.Temporary))
            {
                var at = game.Market.Days.IndexOf(news.Date);
                var stock = game.Market.Find(news.Code!)!;
                if (at < first || at + 7 >= stock.Close.Count)
                {
                    continue;
                }

                // 2日目から7日目までの、市場全体と比べた動き。最初に上がったか下がったかで向きを揃える
                var direction = Math.Sign(stock.Open[at + 1] - stock.Base[at + 1]);
                var later = (double)stock.Close[at + 7] / stock.Close[at + 1] - game.Market.Index[at + 7] / game.Market.Index[at + 1];
                if (news.Kind == NewsKind.Business)
                {
                    business += later * direction;
                    businessCount++;
                }
                else
                {
                    temporary += later * direction;
                    temporaryCount++;
                }
            }
        }

        Assert.True(businessCount > 200 && temporaryCount > 100);
        Assert.True(business / businessCount > 0.01);
        Assert.True(temporary / temporaryCount < -0.01);
    }

    [Fact]
    public void 円安のニュースで自動車は上がりやすく電力は下がりやすい()
    {
        var auto = Companies.Sectors.Single(s => s.Id == "auto");
        var power = Companies.Sectors.Single(s => s.Id == "power");
        var bank = Companies.Sectors.Single(s => s.Id == "bank");
        var estate = Companies.Sectors.Single(s => s.Id == "estate");

        Assert.True(auto.Yen > 0 && power.Yen < 0);
        Assert.True(bank.Rate > 0 && estate.Rate < 0);
    }

    [Fact]
    public void ニュースの翌日に結果と予想の成績が記録される()
    {
        var game = StocksGame.Start(1_000_000, 2);
        while (!game.Market.News.Any(n => n.Date == game.Today && n.Code is not null))
        {
            game.AdvanceDay();
        }

        var news = game.Market.News.First(n => n.Date == game.Today && n.Code is not null);
        news.Prediction = 1;
        Assert.Null(news.Result);
        game.AdvanceDay();

        Assert.Equal(game.Market.Find(news.Code!)!.Change, news.Result!.Close);
        Assert.Equal(news.Result.Close, news.Result.Market + news.Result.Sector + news.Result.Own, 10);
        Assert.Equal(1, game.Market.PredictionCount);
        Assert.Equal(news.Result.Direction == 1 ? 1 : 0, game.Market.PredictionHits);
    }

    [Fact]
    public void あとから加えた会社にも過去の株価が付きほかの会社は変わらない()
    {
        var market = MarketEngine.Create(new SeededRandom(1), Today);
        var before = market.Find("1101")!.Close.ToList();
        market.Stocks.RemoveAll(s => s.Code == "2002");

        Assert.True(MarketEngine.AddMissingCompanies(market));

        Assert.Equal(market.Days.Count, market.Find("2002")!.Close.Count);
        Assert.Equal(Companies.Get("2002").Price, market.Find("2002")!.Last);
        Assert.Equal(before, market.Find("1101")!.Close);
        Assert.False(MarketEngine.AddMissingCompanies(market));
    }

    [Fact]
    public void 移動平均は手で計算した値と同じ()
    {
        Assert.Equal([null, null, 20.0, 30.0], StockStats.MovingAverage([10, 20, 30, 40], 3));
    }

    [Fact]
    public void 指標は手で計算した値と同じ()
    {
        var market = MarketEngine.Create(new SeededRandom(1), Today);
        var company = Companies.Get("1101"); // 株価2,400円、1株利益218円、1株純資産2,650円、配当84円
        var stats = StockStats.Of(market.Find("1101")!, company);

        Assert.InRange(stats.Per!.Value, 11.00, 11.02);
        Assert.InRange(stats.Pbr, 0.905, 0.906);
        Assert.Equal(0.035, stats.DividendYield);
        Assert.Null(StockStats.Of(market.Find("1601")!, Companies.Get("1601")).Per);
    }
}
