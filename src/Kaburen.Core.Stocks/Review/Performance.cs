using Kaburen.Core.Stocks.Trading;

namespace Kaburen.Core.Stocks.Review;

/// <summary>買った理由ごとの成績。</summary>
public sealed record ReasonResult(string Reason, int Count, int Wins, long Profit);

/// <summary>これまでの成績のまとめ。損益はすべて、税金を引く前の金額。</summary>
public sealed class Performance
{
    /// <summary>売った取引（古い順）。</summary>
    public IReadOnlyList<Trade> Sold { get; private init; } = [];
    public IReadOnlyList<ReasonResult> Reasons { get; private init; } = [];

    /// <summary>始めてからの営業日数。</summary>
    public int Days { get; private init; }

    /// <summary>始めてからの、総資産とKABU指数の変化率。</summary>
    public double AssetRate { get; private init; }
    public double IndexRate { get; private init; }

    /// <summary>一番多かったときの資産から、どれだけ減ったことがあるか（0.1 = 10%減）。</summary>
    public double MaxDrawdown { get; private init; }

    public int SoldCount => Sold.Count;
    public int WinCount => Sold.Count(t => t.Profit > 0);
    public int LossCount => Sold.Count(t => t.Profit < 0);
    public double WinRate => SoldCount == 0 ? 0 : (double)WinCount / SoldCount;
    public long TotalProfit => Sold.Sum(t => t.Profit);
    public long AverageProfit => Average(Sold.Where(t => t.Profit > 0));
    public long AverageLoss => -Average(Sold.Where(t => t.Profit < 0));

    /// <summary>平均の利益が、平均の損失の何倍か。</summary>
    public double ProfitLossRatio => AverageLoss == 0 ? 0 : (double)AverageProfit / AverageLoss;

    public static Performance Of(StocksGame game)
    {
        var trading = game.Trading;
        var sold = trading.Trades.Where(t => t.Side == OrderSide.Sell).ToList();
        var assets = trading.AssetHistory;

        long peak = 0;
        double drawdown = 0;
        foreach (var value in assets)
        {
            peak = Math.Max(peak, value);
            drawdown = Math.Max(drawdown, 1 - (double)value / peak);
        }

        return new Performance
        {
            Sold = sold,
            // 理由を複数選んだ取引は、それぞれの理由に数える
            Reasons = sold.SelectMany(t => t.BuyReasons.Select(r => (Reason: r, Trade: t)))
                .GroupBy(x => x.Reason)
                .Select(g => new ReasonResult(g.Key, g.Count(), g.Count(x => x.Trade.Profit > 0), g.Sum(x => x.Trade.Profit)))
                .OrderByDescending(r => r.Profit).ToList(),
            Days = assets.Count - 1,
            AssetRate = (double)TradingDesk.TotalAssets(game) / assets[0] - 1,
            IndexRate = trading.IndexHistory[^1] / trading.IndexHistory[0] - 1,
            MaxDrawdown = drawdown,
        };
    }

    private static long Average(IEnumerable<Trade> trades)
    {
        var profits = trades.Select(t => t.Profit).ToList();
        return profits.Count == 0 ? 0 : (long)Math.Round(profits.Average());
    }
}
