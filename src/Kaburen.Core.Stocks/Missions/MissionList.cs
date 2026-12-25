using Kaburen.Core.Common.Calendar;
using Kaburen.Core.Stocks.Data;
using Kaburen.Core.Stocks.Trading;

namespace Kaburen.Core.Stocks.Missions;

/// <summary>基本の操作を一通り経験するための課題。</summary>
/// <param name="Id">保存データに書く名前。後から変えないこと。</param>
/// <param name="Path">この課題に取り組む画面のURL。</param>
public sealed record Mission(string Id, string Title, string Hint, string Path, Func<StocksGame, bool> IsAchieved);

public static class MissionList
{
    /// <summary>会社の画面を開いたことを表す目印。</summary>
    public const string OpenedCompany = "company";

    /// <summary>注文を訂正したことを表す目印。</summary>
    public const string AmendedOrder = "amend";

    public static IReadOnlyList<Mission> All { get; } =
    [
        new("company", "会社を1つ選び、強みとリスクを読む", "「銘柄」から気になる会社を開きます。", "stocks/list",
            g => g.Marks.Contains(OpenedCompany)),
        new("predict", "ニュースを読んで、次の日の動きを予想する", "「マーケット」の今夜のニュースで、上がる・動かない・下がるを選びます。", "stocks/market",
            g => g.Market.PredictionCount > 0 || g.Market.News.Exists(n => n.Prediction is not null)),
        new("odd", "単元未満株を買う", "会社の画面の「取引」で、1〜99株を入力します。", "stocks/list",
            g => g.Trading.Trades.Exists(t => t is { Side: OrderSide.Buy, Shares: < TradingDesk.Lot })),
        new("market", "100株を成行で買う", "「取引」で100株を入力し、価格で「成行」を選びます。", "stocks/list",
            g => g.Trading.Trades.Exists(t => t is { Side: OrderSide.Buy, Type: OrderType.Market, Shares: >= TradingDesk.Lot })),
        new("limit", "100株を指値で買う", "今の株価より少し安い指値にして、期間を「今週中」にすると約定しやすくなります。", "stocks/list",
            g => g.Trading.Trades.Exists(t => t is { Side: OrderSide.Buy, Type: OrderType.Limit })),
        new("stop", "逆指値で損切りを予約する", "100株以上を買うときに「損切りの予約」を選ぶか、持っている株に売りの逆指値を出します。", "stocks/account",
            g => g.Trading.OpenOrders.Any(o => o is { Side: OrderSide.Sell, Type: OrderType.Stop })),
        new("change", "出した注文を訂正するか、取り消す", "「注文照会」の「訂正」か「取消」を押します。", "stocks/orders",
            g => g.Marks.Contains(AmendedOrder) || g.Trading.Orders.Exists(o => o.Status == OrderStatus.Cancelled)),
        new("spread", "3つの業種の株を同時に持つ", "単元未満株を使うと、少ない資金でも分けて持てます。", "stocks/list",
            g => g.Trading.Holdings.Select(h => Companies.Get(h.Code).SectorId).Distinct().Count() >= 3),
        new("earnings", "決算の発表をまたいで株を持つ", "「マーケット」の予定で決算の近い会社を探し、発表の翌日まで持ちます。", "stocks/market",
            HeldThroughEarnings),
        new("sell", "株を売って、損益を確定させる", "「口座管理」の「現物売」から売ります。利益でも損でもかまいません。", "stocks/account",
            g => g.Trading.Trades.Exists(t => t.Side == OrderSide.Sell)),
        new("review", "売った取引に、振り返りを書く", "「振り返り」の売った取引に、良かった点や次に変えることを書きます。", "stocks/review",
            g => g.Trading.Trades.Exists(t => t.Review.Length > 0)),
    ];

    /// <summary>新しく達成した課題を記録し、その一覧を返す。一度達成した課題は、後で条件が崩れても達成のまま。</summary>
    public static IReadOnlyList<Mission> Update(StocksGame game)
    {
        var achieved = All.Where(m => !game.Missions.Contains(m.Id) && m.IsAchieved(game)).ToList();
        game.Missions.AddRange(achieved.Select(m => m.Id));
        return achieved;
    }

    public static Mission? Next(StocksGame game) => All.FirstOrDefault(m => !game.Missions.Contains(m.Id));

    // 前の営業日の夜に決算があり、それより前から持っている株が今日も残っているか
    private static bool HeldThroughEarnings(StocksGame game)
    {
        if (game.Market.Days.Count < 2)
        {
            return false;
        }

        var yesterday = game.Market.Days[^2];
        return game.Trading.Holdings.Exists(h => h.OpenedOn <= yesterday && Companies.Get(h.Code).IsEarningsDay(yesterday));
    }
}
