using Kaburen.Core.Stocks.Market;

namespace Kaburen.Core.Stocks.Tests;

public class NewsRewriteTests
{
    private const string Title = "あさぎり自動車、北の工場で新型車の増産を決定";
    private const string Body = "発売した小型車の注文が各地で増え、工場の働き手を新たに集めて生産を増やす。";

    private static MarketState Market(NewsKind kind = NewsKind.Business)
    {
        var day = new DateOnly(2027, 1, 4);
        return new MarketState
        {
            Days = [day],
            News = [new NewsItem { Id = 1, Date = day, Kind = kind, Code = "1101", Title = "あさぎり自動車、新型車の受注が計画の2倍に", Body = "受注が計画を上回った。", Guide = "読み方" }],
        };
    }

    [Fact]
    public void 文章だけを差し替え読み方は変えない()
    {
        var market = Market();
        Assert.True(NewsRewrite.Apply(market, new NewsDraft { Id = 1, Title = Title + "。", Body = Body }));
        var news = market.News[0];
        Assert.Equal(Title, news.Title);
        Assert.Equal("あさぎり自動車、新型車の受注が計画の2倍に", news.OriginalTitle);
        Assert.Equal("読み方", news.Guide);
        Assert.False(NewsRewrite.Apply(market, new NewsDraft { Id = 1, Title = Title, Body = Body }));
    }

    [Theory]
    [InlineData(2, Title, Body)]                                       // 違うニュース
    [InlineData(1, "別の自動車、北の工場で増産を決定", Body)]            // 会社名がない
    [InlineData(1, Title, "短い。")]
    [InlineData(1, Title, "増産を決めた。この知らせを受けて、株価は大きく上がりそうだ。")] // 答えを教えてしまう
    [InlineData(1, "", "")]
    public void おかしな文章は使わない(int id, string title, string body)
    {
        var market = Market();
        Assert.False(NewsRewrite.Apply(market, new NewsDraft { Id = id, Title = title, Body = body }));
        Assert.Equal("受注が計画を上回った。", market.News[0].Body);
    }

    [Fact]
    public void 決算と噂と予想済みのニュースは対象にしない()
    {
        Assert.Equal(1, NewsRewrite.Targets(Market()).Count);
        Assert.Empty(NewsRewrite.Targets(Market(NewsKind.Earnings)));
        Assert.Empty(NewsRewrite.Targets(Market(NewsKind.Rumor)));
        var market = Market();
        market.News[0].Prediction = 1;
        Assert.Empty(NewsRewrite.Targets(market));
    }

    [Fact]
    public void 書き直しても株価の動きは変わらない()
    {
        var (a, b) = (StocksGame.Start(1_000_000, 5), StocksGame.Start(1_000_000, 5));
        var count = 0;
        for (var day = 0; day < 80; day++)
        {
            foreach (var n in NewsRewrite.Targets(b.Market))
            {
                var name = n.Code is null ? "" : Data.Companies.Get(n.Code).Name;
                count += NewsRewrite.Apply(b.Market, new NewsDraft { Id = n.Id, Title = $"{name}の新しい見出しその{n.Id}", Body = Body }) ? 1 : 0;
            }

            a.AdvanceDay();
            b.AdvanceDay();
        }

        Assert.True(count > 30);
        Assert.Equal(string.Join(",", a.Market.Stocks.Select(s => s.Last)), string.Join(",", b.Market.Stocks.Select(s => s.Last)));
    }
}
