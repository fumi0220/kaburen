using Kaburen.Core.Stocks.Coach;
using Kaburen.Core.Stocks.Data;
using Kaburen.Core.Stocks.Trading;

namespace Kaburen.Core.Stocks.Tests;

public class QuestionTextTests
{
    [Fact]
    public void 注文の判断と会社の状況が質問文に入る()
    {
        var game = StocksGame.Start(1_000_000, 1);
        var text = QuestionText.ForStock(game, "1101", new Order
        {
            Code = "1101", Side = OrderSide.Buy, Type = OrderType.Limit, Price = 2_380, Shares = 100,
            Reasons = ["割安だと思う"], Memo = "円安が続きそう", StopLossPercent = 8,
        });

        Assert.Contains("あさぎり自動車（自動車）", text);
        Assert.Contains("株価2,400円", text);
        Assert.Contains("この会社の株は持っていない", text);
        Assert.Contains("【私の判断】買う／100株", text);
        Assert.Contains("理由：割安だと思う", text);
        Assert.Contains("買値から8%下", text);
        Assert.Contains("メモ：円安が続きそう", text);
        Assert.Contains("すべて架空です", text);
    }

    [Fact]
    public void 注文がなければ判断の欄は入らない()
    {
        Assert.DoesNotContain("【私の判断】", QuestionText.ForStock(StocksGame.Start(1_000_000, 1), "1101"));
    }

    [Fact]
    public void 売った取引の結果と理由が質問文に入る()
    {
        var text = QuestionText.ForTrade(new Trade
        {
            Code = "1101", Side = OrderSide.Sell, Shares = 100, Price = 2_200, Cost = 200_000, IndexChange = 0.02,
            OpenedOn = new DateOnly(2027, 1, 5), Date = new DateOnly(2027, 2, 1),
            BuyReasons = ["割安だと思った"], Reasons = ["目標の値段に届いた"], Review = "早く売りすぎた",
        });

        Assert.Contains("損益は+10.0%（税金を引く前20,000円）", text);
        Assert.Contains("市場平均（架空の指数）は+2.0%", text);
        Assert.Contains("1/5に買い、2/1に売った", text);
        Assert.Contains("【自分の振り返り】早く売りすぎた", text);
    }

    [Fact]
    public void すべての会社とすべての日に質問文を作れて長くなりすぎない()
    {
        var game = StocksGame.Start(1_000_000, 3);
        for (var day = 0; day < 60; day++)
        {
            foreach (var company in Companies.All)
            {
                Assert.InRange(QuestionText.ForStock(game, company.Code).Length, 200, 2_000);
            }

            Assert.InRange(QuestionText.ForReview(game).Length, 100, 2_000);
            game.AdvanceDay();
        }
    }
}
