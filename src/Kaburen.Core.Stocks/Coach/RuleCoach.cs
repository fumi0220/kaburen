using Kaburen.Core.Common.Accounts;
using Kaburen.Core.Common.Calendar;
using Kaburen.Core.Stocks.Data;
using Kaburen.Core.Stocks.Market;
using Kaburen.Core.Stocks.Review;
using Kaburen.Core.Stocks.Trading;

namespace Kaburen.Core.Stocks.Coach;

public enum CoachTone { Info, Good, Caution }

/// <summary>コーチのコメント1件。</summary>
public sealed record CoachComment(CoachTone Tone, string Title, string Text);

/// <summary>
/// 画面の数字をもとに、決まったルールでコメントするコーチ。
/// 売買の正解は言わず、見るべき点だけを伝える。
/// </summary>
public static class RuleCoach
{
    /// <summary>1社について、割安さ・流れ・過熱・予定・集中の5つの点からコメントする。</summary>
    public static IReadOnlyList<CoachComment> ForStock(StocksGame game, string code)
    {
        var company = Companies.Get(code);
        var stock = game.Market.Find(code)!;
        var comments = new List<CoachComment> { Value(game, company, stock), Trend(stock) };
        if (Heat(stock) is { } heat)
        {
            comments.Add(heat);
        }

        comments.AddRange(Schedule(game, company));
        if (game.Market.Rumors.Exists(r => r.Code == code))
        {
            comments.Add(new(CoachTone.Caution, "噂が出ています", "まだ会社が認めていない話で株価が動いています。否定されると急に戻ることがあります。"));
        }

        comments.AddRange(Position(game, company));
        return comments;
    }

    private static CoachComment Value(StocksGame game, Company company, StockSeries stock)
    {
        if (stock.Eps <= 0)
        {
            return new(CoachTone.Caution, "赤字の会社です", "利益が出ていないため、PERでは割安か割高かを判断できません。将来の成長への期待で値段が付いており、期待が変わると大きく動きます。");
        }

        // 赤字の会社を除いた全社の、真ん中のPERと比べる
        var pers = game.Market.Stocks.Where(s => s.Eps > 0).Select(s => s.Last / s.Eps).Order().ToList();
        var middle = pers[pers.Count / 2];
        var per = stock.Last / stock.Eps;
        var text = $"PERは{per:0.0}倍です。このアプリの会社の真ん中は{middle:0.0}倍です。";
        if (per < middle * 0.7)
        {
            return new(CoachTone.Info, "利益に比べると割安に見えます", text + (company.SectorId == "transport"
                ? "ただし、利益の波が大きい業種では、一番もうかっているときにPERが低く見えます。"
                : "ただし、これから利益が減ると見られていて安いこともあります。安い理由を確かめましょう。"));
        }

        return per > middle * 1.4
            ? new(CoachTone.Info, "利益に比べると割高に見えます", text + "成長への期待が高い会社です。期待どおりに伸びないと、下がりやすくなります。")
            : new(CoachTone.Info, "利益に比べて平均的な値段です", text);
    }

    private static CoachComment Trend(StockSeries stock)
    {
        double Average(int days) => stock.Close.TakeLast(days).Average();
        var (short5, long25) = (Average(5), Average(25));
        var before25 = stock.Close.SkipLast(5).TakeLast(25).Average();
        var isRising = long25 > before25;

        if (stock.Last > long25 && short5 > long25 && isRising)
        {
            return new(CoachTone.Info, "上昇の流れです", "株価が25日平均より上にあり、平均線も上を向いています。流れが続くとは限らないので、下がったら売る値段も決めておきましょう。");
        }

        return stock.Last < long25 && short5 < long25 && !isRising
            ? new(CoachTone.Info, "下降の流れです", "株価が25日平均より下にあり、平均線も下を向いています。「安くなった」だけで買うと、さらに下がることがあります。")
            : new(CoachTone.Info, "はっきりした流れはありません", "株価が25日平均の近くで上下しています。チャートだけで判断せず、ニュースや業績もあわせて見ましょう。");
    }

    private static CoachComment? Heat(StockSeries stock)
    {
        var gap = stock.Last / stock.Close.TakeLast(25).Average() - 1;
        return gap switch
        {
            > 0.12 => new(CoachTone.Caution, "短い間に上がりすぎているかもしれません", $"25日平均より{gap * 100:0}%高い水準です。買った直後に下がりやすいので、あわてて追いかけないようにしましょう。"),
            < -0.12 => new(CoachTone.Caution, "短い間に大きく下がっています", $"25日平均より{-gap * 100:0}%低い水準です。反発することもありますが、下がった理由が続くものかを先に確かめましょう。"),
            _ => null,
        };
    }

    private static IEnumerable<CoachComment> Schedule(StocksGame game, Company company)
    {
        for (var i = 1; i <= 5; i++)
        {
            var day = BusinessCalendar.AddBusinessDays(game.Today, i);
            if (company.IsEarningsDay(day))
            {
                yield return new(CoachTone.Caution, "決算の発表が近づいています", $"{i}営業日後（{day.Month}/{day.Day}）の夜に決算が出ます。翌日の株価は、良い方にも悪い方にも大きく動きやすくなります。持ったまま迎えるかを決めておきましょう。");
            }

            if (company.IsLastCumDividendDate(day))
            {
                yield return new(CoachTone.Info, "配当の権利の日が近づいています", $"{i}営業日後（{day.Month}/{day.Day}）が権利付き最終日です。その日の終わりに持っていると、1株{company.DividendPerTime}円の配当を受け取れます。翌日は、その分だけ株価が下がりやすくなります。");
            }
        }
    }

    private static IEnumerable<CoachComment> Position(StocksGame game, Company company)
    {
        var held = game.Trading.Holdings.Where(h => h.Code == company.Code).ToList();
        if (held.Count == 0)
        {
            yield break;
        }

        var value = held.Sum(h => TradingDesk.ValueOf(game, h));
        var share = (double)value / TradingDesk.TotalAssets(game);
        if (share > 0.4)
        {
            yield return new(CoachTone.Caution, "1社に資金が集まっています", $"総資産の{share * 100:0}%がこの会社です。悪いニュースが1つ出るだけで、資産が大きく減ります。");
        }

        var cost = held.Sum(h => h.Cost);
        var rate = (double)value / cost - 1;
        if (rate < -0.1)
        {
            yield return new(CoachTone.Caution, "損失が10%を超えています", $"買った値段から{-rate * 100:0}%下がっています。買った理由が今も変わっていないかを確かめ、変わっていたら売ることも考えましょう。");
        }

        var hasStop = game.Trading.OpenOrders.Any(o => o.Code == company.Code && o is { Side: OrderSide.Sell, Type: OrderType.Stop });
        if (!hasStop && held.Any(h => h.Shares >= TradingDesk.Lot))
        {
            yield return new(CoachTone.Info, "損切りの注文が出ていません", "どこまで下がったら売るかを決めて、逆指値の売り注文を出しておくと、大きな損を防ぎやすくなります。");
        }
    }

    /// <summary>振り返り画面のアドバイス。これまでの売買の傾向から、当てはまるものだけを出す。</summary>
    public static IReadOnlyList<CoachComment> ForReview(StocksGame game)
    {
        var p = Performance.Of(game);
        var comments = new List<CoachComment>();
        if (p.SoldCount == 0)
        {
            comments.Add(new(CoachTone.Info, "まだ売った取引がありません", "株を売ると、勝率や理由ごとの成績がここで見られます。買うときに「いくらになったら売るか」を決めておくと、振り返りやすくなります。"));
        }

        if (p.WinCount > 0 && p.LossCount > 0)
        {
            comments.Add(p.ProfitLossRatio >= 1.5
                ? new(CoachTone.Good, "利益を伸ばし、損を小さくできています", $"平均の利益は平均の損失の{p.ProfitLossRatio:0.0}倍です。この形なら、勝率が半分より低くても資産が増えます。")
                : p.ProfitLossRatio < 1
                    ? new(CoachTone.Caution, "1回の損が、1回の利益より大きくなっています", $"平均の利益は{YenFormat.Full(p.AverageProfit)}、平均の損失は{YenFormat.Full(p.AverageLoss)}です。勝つ回数が多くても、資産が減ることがあります。損切りの値段を先に決めてみましょう。")
                    : new(CoachTone.Info, "利益と損失の大きさは同じくらいです", $"平均の利益は平均の損失の{p.ProfitLossRatio:0.0}倍です。損を小さくするか、利益の出ている株を長めに持つと、比率が良くなります。"));
        }

        var bigLosses = p.Sold.Count(t => t.ProfitRate < -0.1);
        if (bigLosses > 0)
        {
            comments.Add(new(CoachTone.Caution, $"10%を超える損が{bigLosses}回ありました", "10%の損は、約11%上がれば取り戻せますが、50%の損を取り戻すには2倍になる必要があります。大きな損を避けることが一番大切です。"));
        }

        var vague = p.Sold.Count(t => t.BuyReasons.Contains("なんとなく"));
        if (vague > 0)
        {
            comments.Add(new(CoachTone.Caution, $"「なんとなく」で買った取引が{vague}回ありました", "理由がないと、結果が良くても悪くても次に活かせません。1つでよいので、買う理由を決めてから注文しましょう。"));
        }

        if (p.Reasons.Where(r => r.Count >= 3).OrderByDescending(r => r.Profit).FirstOrDefault() is { Profit: > 0 } best)
        {
            comments.Add(new(CoachTone.Good, $"「{best.Reason}」で買った取引の成績が良いです", $"{best.Count}回で合計{YenFormat.Full(best.Profit)}の利益です。回数が少ないうちは偶然のこともあるので、同じ考え方で続けて確かめましょう。"));
        }

        var total = TradingDesk.TotalAssets(game);
        var top = game.Trading.Holdings.GroupBy(h => h.Code).Select(g => (g.Key, Value: g.Sum(h => TradingDesk.ValueOf(game, h))))
            .OrderByDescending(x => x.Value).FirstOrDefault();
        if (top.Key is not null && top.Value > total * 0.4)
        {
            comments.Add(new(CoachTone.Caution, $"{Companies.Get(top.Key).Name}に資金が集まっています", $"総資産の{100.0 * top.Value / total:0}%です。業種の違う会社に分けると、1社の悪いニュースの影響が小さくなります。"));
        }

        if (p.Days >= 20)
        {
            comments.Add(p.AssetRate >= p.IndexRate
                ? new(CoachTone.Good, "市場平均を上回っています", $"資産は{Signed(p.AssetRate)}、KABU指数は{Signed(p.IndexRate)}です。1つの大きな当たりのおかげか、安定して勝っているのかを、取引の履歴で確かめましょう。")
                : new(CoachTone.Info, "市場平均を下回っています", $"資産は{Signed(p.AssetRate)}、KABU指数は{Signed(p.IndexRate)}です。市場平均に勝ち続けるのは、プロでも難しいことです。現金が多すぎないか、売買が多すぎないかも見直してみましょう。"));
        }

        return comments;
    }

    /// <summary>売った取引1件へのひとこと。</summary>
    public static string ForTrade(Trade trade)
    {
        if (trade.BuyReasons.Count == 0 || trade.BuyReasons.Contains("なんとなく"))
        {
            return "買う理由がはっきりしていませんでした。次は、理由と売る条件を先に決めてみましょう。";
        }

        if (trade.Profit >= 0)
        {
            return trade.ProfitRate < trade.IndexChange
                ? "利益は出ましたが、同じ期間の市場全体の上がり方のほうが大きい取引でした。"
                : "市場全体を上回る利益でした。買った理由のとおりに動いたのか、偶然だったのかを確かめましょう。";
        }

        return trade.ProfitRate >= -0.1
            ? "損は出ましたが、10%以内に抑えられました。小さな損で終えるのは大切な技術です。"
            : "損が10%を超えました。買う前に売る値段を決めておくと、小さく抑えやすくなります。";
    }

    private static string Signed(double rate) => (rate >= 0 ? "+" : "−") + $"{Math.Abs(rate) * 100:0.0}%";
}
