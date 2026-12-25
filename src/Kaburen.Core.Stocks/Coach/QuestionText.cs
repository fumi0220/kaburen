using System.Text;
using Kaburen.Core.Common.Accounts;
using Kaburen.Core.Stocks.Data;
using Kaburen.Core.Stocks.Market;
using Kaburen.Core.Stocks.Review;
using Kaburen.Core.Stocks.Trading;

namespace Kaburen.Core.Stocks.Coach;

/// <summary>「Claudeで詳しく聞く」で使う質問文を組み立てる。入れるのは、架空の市場のデータと練習の記録だけ。</summary>
public static class QuestionText
{
    private const string Intro = "私は株式投資の初心者で、架空の株式市場で売買の練習をしています。";
    private const string Rules = "売買の正解を決めつけず、専門用語には短い説明を付けてください。\n※会社・株価・ニュースはすべて架空です。実在の会社とは関係ありません。";

    /// <summary>1つの会社についての質問。order があれば、注文の判断も入れる。</summary>
    public static string ForStock(StocksGame game, string code, Order? order = null)
    {
        var company = Companies.Get(code);
        var stock = game.Market.Find(code)!;
        var stats = StockStats.Of(stock, company);
        var sector = Companies.SectorOf(company);
        var text = new StringBuilder();

        text.Append(Intro).Append('\n').Append(order is null
            ? "次の会社について、注目する点と注意点、株価が動きそうな理由を、初心者にも分かる言葉で教えてください。"
            : "次の状況で、私の判断の良い点と注意点を、初心者にも分かる言葉で教えてください。").Append("\n\n");

        text.Append($"【銘柄】{company.Name}（{sector.Name}）\n");
        text.Append($"【会社情報】{company.Business}強み：{company.Strength}リスク：{company.Risk}\n");
        text.Append($"【指標】株価{stock.Last:#,0}円、PER {(stats.Per is { } per ? $"{per:0.0}倍" : "計算できない（赤字）")}、PBR {stats.Pbr:0.00}倍、配当利回り{Percent(stats.DividendYield, sign: false)}、1日の値動きは平均で上下{Percent(stats.DailySwing, sign: false)}\n");
        text.Append($"【直近の株価の動き】今日の変化{Percent(stock.Change)}、20営業日前からの変化{Percent(stats.Change20)}、直近10営業日の終値：{string.Join("→", stock.Close.TakeLast(10))}円\n");
        text.Append($"【市場全体】KABU指数（架空の市場平均）は今日{Percent(game.Market.IndexChange)}\n");

        var news = game.Market.News.Where(n => n.Code == code && n.Body.Length > 0).TakeLast(3)
            .Concat(game.Market.News.Where(n => n.Code is null && n.Body.Length > 0).TakeLast(1)).ToList();
        text.Append("【関連ニュース】").Append(news.Count == 0 ? "なし\n" : "\n");
        foreach (var item in news)
        {
            text.Append($"・{item.Date.Month}/{item.Date.Day} {item.Title}。{item.Body}\n");
        }

        text.Append("【保有状況】");
        var holdings = game.Trading.Holdings.Where(h => h.Code == code).ToList();
        if (holdings.Count == 0)
        {
            text.Append("この会社の株は持っていない。");
        }
        else
        {
            var shares = holdings.Sum(h => h.Shares);
            var average = (double)holdings.Sum(h => h.Cost) / shares;
            text.Append($"{shares:#,0}株を平均{average:#,0}円で保有（含み損益{Percent(stock.Last / average - 1)}）。");
        }

        text.Append($"総資産{YenFormat.Full(TradingDesk.TotalAssets(game))}、うち現金{YenFormat.Full(game.Cash)}\n");

        if (order is not null)
        {
            text.Append($"【私の判断】{(order.Side == OrderSide.Buy ? "買う" : "売る")}／{order.Shares:#,0}株、{TradingDesk.DescribePrice(order)}");
            text.Append($"／理由：{(order.Reasons.Count == 0 ? "なし" : string.Join("、", order.Reasons))}");
            text.Append(order.StopLossPercent > 0 ? $"／損切りの予約：買値から{order.StopLossPercent}%下" : "");
            text.Append(order.Memo.Trim().Length > 0 ? $"／メモ：{order.Memo.Trim()}" : "").Append('\n');
        }

        return text.Append('\n').Append(Rules).ToString();
    }

    /// <summary>売った取引1件の振り返りについての質問。</summary>
    public static string ForTrade(Trade trade)
    {
        var company = Companies.Get(trade.Code);
        var text = new StringBuilder();
        text.Append(Intro).Append("\n売り終えた次の取引について、良かった点と、次に変えるとよいことを、初心者にも分かる言葉で教えてください。\n\n");
        text.Append($"【銘柄】{company.Name}（{Companies.SectorOf(company).Name}）。{company.Business}\n");
        text.Append($"【結果】{trade.Shares:#,0}株を{trade.Price:#,0}円で売り、損益は{Percent(trade.ProfitRate)}（税金を引く前{YenFormat.Full(trade.Profit)}）。同じ期間の市場平均（架空の指数）は{Percent(trade.IndexChange)}\n");
        text.Append($"【期間】{(trade.OpenedOn is { } opened ? $"{opened.Month}/{opened.Day}" : "不明")}に買い、{trade.Date.Month}/{trade.Date.Day}に売った{(trade.IsAutoStop ? "（損切りの予約による）" : "")}\n");
        text.Append($"【買った理由】{(trade.BuyReasons.Count == 0 ? "なし" : string.Join("、", trade.BuyReasons))}\n");
        text.Append($"【売った理由】{(trade.Reasons.Count == 0 ? "なし" : string.Join("、", trade.Reasons))}\n");
        text.Append(trade.Memo.Length > 0 ? $"【メモ】{trade.Memo}\n" : "");
        text.Append(trade.Review.Length > 0 ? $"【自分の振り返り】{trade.Review}\n" : "");
        return text.Append('\n').Append(Rules).ToString();
    }

    /// <summary>成績全体の振り返りについての質問。</summary>
    public static string ForReview(StocksGame game)
    {
        var p = Performance.Of(game);
        var text = new StringBuilder();
        text.Append(Intro).Append("\n次の成績から、私の売買の良い点とくせ、次に気を付けることを、初心者にも分かる言葉で教えてください。\n\n");
        text.Append($"【成績】{p.Days}営業日で資産は{Percent(p.AssetRate)}、市場平均（架空の指数）は{Percent(p.IndexRate)}、最大の落ち込み{Percent(p.MaxDrawdown, sign: false)}\n");
        text.Append($"【売買】売った回数{p.SoldCount}回");
        if (p.SoldCount > 0)
        {
            text.Append($"、勝率{p.WinRate * 100:0}%、平均の利益{YenFormat.Full(p.AverageProfit)}、平均の損失{YenFormat.Full(p.AverageLoss)}");
        }

        text.Append('\n');
        if (p.Reasons.Count > 0)
        {
            text.Append("【買った理由ごとの成績】\n");
            foreach (var r in p.Reasons)
            {
                text.Append($"・{r.Reason}：{r.Count}回中{r.Wins}回が利益、合計{YenFormat.Full(r.Profit)}\n");
            }
        }

        if (p.SoldCount > 0)
        {
            text.Append("【最近売った取引】\n");
            foreach (var t in p.Sold.TakeLast(5))
            {
                text.Append($"・{Companies.Get(t.Code).Name}：{Percent(t.ProfitRate)}、買った理由：{string.Join("、", t.BuyReasons)}、売った理由：{string.Join("、", t.Reasons)}");
                text.Append(t.Review.Length > 0 ? $"、自分の振り返り：{t.Review}\n" : "\n");
            }
        }

        var held = game.Trading.Holdings.GroupBy(h => h.Code).Select(g =>
            $"{Companies.Get(g.Key).Name}（資産の{100.0 * g.Sum(h => TradingDesk.ValueOf(game, h)) / TradingDesk.TotalAssets(game):0}%）").ToList();
        text.Append($"【保有中】{(held.Count == 0 ? "なし" : string.Join("、", held))}\n");
        return text.Append('\n').Append(Rules).ToString();
    }

    private static string Percent(double rate, bool sign = true)
    {
        var value = Math.Round(rate * 100, 1);
        return (sign && value > 0 ? "+" : "") + value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "%";
    }
}
