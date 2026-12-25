using Kaburen.Core.Stocks.Data;

namespace Kaburen.Core.Stocks.Market;

/// <summary>株価と業績から計算する指標。</summary>
public sealed record StockStats(
    double? Per, double Pbr, double DividendYield, int High, int Low, double DailySwing, double Change20)
{
    public static StockStats Of(StockSeries stock, Company company)
    {
        var from = Math.Max(1, stock.Close.Count - 245); // 約1年分
        var changes = Enumerable.Range(from, stock.Close.Count - from).Select(stock.ChangeAt).ToList();
        var mean = changes.Average();
        var last = stock.Close.Count - 1;

        return new StockStats(
            Per: stock.Eps > 0 ? stock.Last / stock.Eps : null, // 赤字のときは計算できない
            Pbr: stock.Last / company.Bps,
            DividendYield: (double)company.Dividend / stock.Last,
            High: stock.High.Skip(from).Max(),
            Low: stock.Low.Skip(from).Min(),
            DailySwing: Math.Sqrt(changes.Average(c => (c - mean) * (c - mean))),
            Change20: last < 20 ? 0 : (double)stock.Last / stock.Close[last - 20] - 1);
    }

    /// <summary>移動平均。計算に必要な日数が足りないところは null。</summary>
    public static double?[] MovingAverage(IReadOnlyList<int> values, int days)
    {
        var result = new double?[values.Count];
        long sum = 0;
        for (var i = 0; i < values.Count; i++)
        {
            sum += values[i];
            if (i >= days)
            {
                sum -= values[i - days];
            }

            if (i >= days - 1)
            {
                result[i] = (double)sum / days;
            }
        }

        return result;
    }
}
