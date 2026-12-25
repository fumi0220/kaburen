namespace Kaburen.Core.Stocks.Market;

/// <summary>
/// 値段の刻み（呼値の単位）と、1日に動ける幅（制限値幅）。
/// 東京証券取引所の表に合わせている（刻みは「その他の銘柄」。2026年12月時点）。
/// </summary>
public static class PriceRules
{
    // （この値段以下, 刻み）
    private static readonly (int Max, int Tick)[] Ticks =
        [(3_000, 1), (5_000, 5), (30_000, 10), (50_000, 50), (300_000, 100), (500_000, 500), (int.MaxValue, 1_000)];

    // （この値段未満, 上下の幅）
    private static readonly (int Under, int Width)[] Limits =
    [
        (100, 30), (200, 50), (500, 80), (700, 100), (1_000, 150), (1_500, 300), (2_000, 400), (3_000, 500),
        (5_000, 700), (7_000, 1_000), (10_000, 1_500), (15_000, 3_000), (20_000, 4_000), (30_000, 5_000),
        (50_000, 7_000), (70_000, 10_000), (100_000, 15_000), (150_000, 30_000), (200_000, 40_000),
        (300_000, 50_000), (500_000, 70_000), (700_000, 100_000), (int.MaxValue, 150_000),
    ];

    public static int TickSize(int price) => Ticks.First(t => price <= t.Max).Tick;

    public static int LimitWidth(int basePrice) => Limits.First(l => basePrice < l.Under).Width;

    /// <summary>その日に動ける下限と上限。基準値段（ふつうは前日の終値）から決まる。</summary>
    public static (int Low, int High) DailyRange(int basePrice)
    {
        var width = LimitWidth(basePrice);
        return (Math.Max(1, RoundUp(basePrice - width)), RoundDown(basePrice + width));
    }

    public static bool IsOnTick(int price) => price > 0 && price % TickSize(price) == 0;

    /// <summary>刻みに合う、いちばん近い値段にする。</summary>
    public static int Round(double price)
    {
        var yen = (int)Math.Max(1, Math.Round(price));
        var tick = TickSize(yen);
        return Math.Max(1, (int)Math.Round((double)yen / tick) * tick);
    }

    public static int RoundDown(int price)
    {
        var tick = TickSize(Math.Max(1, price));
        return price / tick * tick;
    }

    public static int RoundUp(int price)
    {
        if (price <= 1)
        {
            return 1;
        }

        var tick = TickSize(price);
        return (price + tick - 1) / tick * tick;
    }
}
