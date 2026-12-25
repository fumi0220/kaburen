using Kaburen.Core.Common.Calendar;
using Kaburen.Core.Common.Random;
using Kaburen.Core.Stocks.Data;

namespace Kaburen.Core.Stocks.Market;

/// <summary>架空市場を作り、1営業日ずつ進める。</summary>
public static class MarketEngine
{
    /// <summary>ゲームを始める前に作っておく株価の日数。</summary>
    public const int HistoryDays = 160;

    private const double StartIndex = 2_000;

    /// <summary>ニュースの本文を残す日数と、見出しを残す日数（チャートの印に使う）。</summary>
    private const int KeepBodyDays = 60;
    private const int KeepTitleDays = 240;

    /// <summary>today を最後の日とする市場を作る。過去の株価も作り、最後の日の株価を会社ごとの設定に合わせる。</summary>
    public static MarketState Create(SeededRandom random, DateOnly today)
    {
        var day = today;
        for (var i = 0; i < HistoryDays; i++)
        {
            day = Previous(day);
        }

        var market = new MarketState { Days = [day], Index = [StartIndex] };
        foreach (var company in Companies.All)
        {
            market.Stocks.Add(FirstDay(company, random));
        }

        while (market.Days[^1] < today)
        {
            Step(market, random);
        }

        // 最後の日の株価が設定どおりになるよう、過去の株価を同じ割合で直す
        foreach (var stock in market.Stocks)
        {
            Rescale(stock, Companies.Get(stock.Code));
        }

        var ratio = StartIndex / market.Index[^1];
        market.Index = market.Index.Select(v => Math.Round(v * ratio, 2)).ToList();
        return market;
    }

    /// <summary>次の営業日の取引を行い、その夜のニュースを出す。</summary>
    public static void Step(MarketState market, SeededRandom random)
    {
        var yesterday = market.Days[^1];
        var today = BusinessCalendar.Next(yesterday);
        market.Days.Add(today);

        // 市場全体と業種の動き。夜のニュースの分（Gap）は始値に、残りは取引時間中に反映する
        var marketMove = 0.0006 + 0.0085 * random.NextGaussian();
        var marketGap = marketMove * 0.35;
        var sectorMoves = Companies.Sectors.ToDictionary(s => s.Id, _ => 0.0045 * random.NextGaussian());

        double weighted = 0, total = 0;
        foreach (var stock in market.Stocks)
        {
            var company = Companies.Get(stock.Code);
            var previousClose = stock.Last;
            var effects = market.Effects.Where(e => e.Code == stock.Code || e.SectorId == company.SectorId).ToList();
            var sectorEffects = effects.Where(e => e.SectorId is not null).ToList();
            var ownEffects = effects.Where(e => e.Code is not null).ToList();

            var sectorGap = sectorMoves[company.SectorId] * 0.35 + sectorEffects.Sum(e => e.Gap);
            var sectorDay = sectorMoves[company.SectorId] * 0.65 + sectorEffects.Sum(DailyMove);
            var ownGap = ownEffects.Sum(e => e.Gap) + stock.Carry + company.Volatility * 0.4 * random.NextGaussian();
            var ownDay = ownEffects.Sum(DailyMove) + company.Volatility * 0.9 * random.NextGaussian() + Pull(stock, company);

            var gap = company.Beta * marketGap + sectorGap + ownGap;
            var move = gap + company.Beta * (marketMove - marketGap) + sectorDay + ownDay;
            Trade(stock, company, today, gap, move, random);

            stock.MarketPart = company.Beta * marketMove;
            stock.SectorPart = sectorGap + sectorDay;

            var weight = (double)company.Shares * previousClose;
            weighted += weight * ((double)stock.Last / previousClose - 1);
            total += weight;
        }

        market.Index.Add(Math.Round(market.Index[^1] * (1 + weighted / total), 2));
        AgeEffects(market);
        Settle(market, yesterday);
        NewsDesk.Publish(market, random);
        Trim(market, today);
    }

    /// <summary>あとから追加された会社を、過去の株価ごと市場に加える。</summary>
    public static bool AddMissingCompanies(MarketState market)
    {
        var added = false;
        foreach (var company in Companies.All.Where(c => market.Find(c.Code) is null))
        {
            // 会社ごとに決まった種を使い、ほかの会社の展開には影響させない
            var random = new SeededRandom(ulong.Parse(company.Code) * 7_919);
            var stock = FirstDay(company, random);
            for (var i = 1; i < market.Days.Count; i++)
            {
                var marketMove = market.Index[i] / market.Index[i - 1] - 1;
                var own = company.Volatility * random.NextGaussian() + Pull(stock, company);
                Trade(stock, company, market.Days[i], company.Beta * marketMove * 0.35 + own * 0.4, company.Beta * marketMove + own, random);
            }

            Rescale(stock, company);
            market.Stocks.Add(stock);
            added = true;
        }

        return added;
    }

    /// <summary>これからの予定（決算と配当）。</summary>
    public static IEnumerable<MarketEvent> Upcoming(DateOnly today, int businessDays)
    {
        // 今日の夜の決算はもうニュースになっているため、明日から先を調べる
        var day = today;
        for (var i = 0; i < businessDays; i++)
        {
            day = BusinessCalendar.Next(day);
            foreach (var company in Companies.All)
            {
                if (company.IsEarningsDay(day))
                {
                    yield return new(day, company, EventKind.Earnings);
                }

                if (company.IsLastCumDividendDate(day))
                {
                    yield return new(day, company, EventKind.LastCumDividend);
                }

                if (company.IsExDividendDate(day))
                {
                    yield return new(day, company, EventKind.ExDividend);
                }
            }
        }
    }

    /// <summary>1社の1日分の取引。基準値段からの始値の動き（gap）と、終値の動き（move）を受け取る。</summary>
    private static void Trade(StockSeries stock, Company company, DateOnly today, double gap, double move, SeededRandom random)
    {
        var basePrice = stock.Last;
        if (company.IsExDividendDate(today))
        {
            basePrice = Math.Max(1, basePrice - company.DividendPerTime);
        }

        var (low, high) = PriceRules.DailyRange(basePrice);
        int Fit(double price) => Math.Clamp(PriceRules.Round(price), low, high);

        var open = Fit(basePrice * (1 + gap));
        var close = Fit(basePrice * (1 + move));
        var swing = company.Volatility * 0.55;
        var dayHigh = Math.Max(Math.Max(open, close), Fit(Math.Max(open, close) * (1 + swing * Math.Abs(random.NextGaussian()))));
        var dayLow = Math.Min(Math.Min(open, close), Fit(Math.Min(open, close) * (1 - swing * Math.Abs(random.NextGaussian()))));

        // 値幅の上限・下限を大きく超える材料が出た日は、一日中その値段から動かない
        var reach = (double)PriceRules.LimitWidth(basePrice) / basePrice;
        stock.Carry = 0;
        if (Math.Abs(gap) > reach * 1.05)
        {
            open = close = dayHigh = dayLow = gap > 0 ? high : low;
            stock.Carry = gap - Math.Sign(gap) * reach;
        }

        var busy = 1 + Math.Abs(move) / company.Volatility * 0.7;
        var volume = company.Shares * 0.35 * busy * (0.7 + 0.6 * random.NextDouble());

        stock.Base.Add(basePrice);
        stock.Open.Add(open);
        stock.High.Add(dayHigh);
        stock.Low.Add(dayLow);
        stock.Close.Add(close);
        stock.Volume.Add(Math.Max(1, (int)volume));
    }

    /// <summary>利益に見合う水準から離れすぎないよう、少しだけ引き戻す力。</summary>
    private static double Pull(StockSeries stock, Company company)
    {
        // 赤字か利益がごく小さい会社は、最初の株価を目安にする
        var fair = company.Eps > company.Price * 0.02
            ? company.Price * Math.Clamp(stock.Eps / company.Eps, 0.2, 5)
            : company.Price;
        return Math.Clamp(Math.Log(fair / stock.Last) * 0.004, -0.004, 0.004);
    }

    private static double DailyMove(PriceEffect effect) => effect.Gap == 0 && effect.Days > 0 ? effect.Daily : 0;

    private static void AgeEffects(MarketState market)
    {
        foreach (var effect in market.Effects)
        {
            if (effect.Gap != 0)
            {
                effect.Gap = 0;
            }
            else
            {
                effect.Days--;
            }
        }

        market.Effects.RemoveAll(e => e.Days <= 0);
    }

    /// <summary>前の夜のニュースに、今日の結果を書き込む。</summary>
    private static void Settle(MarketState market, DateOnly yesterday)
    {
        foreach (var news in market.News.Where(n => n.Date == yesterday))
        {
            if (news.Code is null)
            {
                news.Result = new NewsResult { Close = market.IndexChange, Market = market.IndexChange };
            }
            else if (market.Find(news.Code) is { } stock)
            {
                news.Result = new NewsResult
                {
                    Open = (double)stock.Open[^1] / stock.Base[^1] - 1,
                    Close = stock.Change,
                    Market = stock.MarketPart,
                    Sector = stock.SectorPart,
                };
            }

            if (news is { Prediction: { } guess, Result: { } result })
            {
                market.PredictionCount++;
                market.PredictionHits += guess == result.Direction ? 1 : 0;
            }
        }
    }

    /// <summary>保存データが大きくなりすぎないよう、古い記録を減らす。</summary>
    private static void Trim(MarketState market, DateOnly today)
    {
        while (market.Days.Count > MarketState.MaxDays)
        {
            market.Days.RemoveAt(0);
            market.Index.RemoveAt(0);
            foreach (var s in market.Stocks)
            {
                foreach (var list in new[] { s.Base, s.Open, s.High, s.Low, s.Close, s.Volume })
                {
                    list.RemoveAt(0);
                }
            }
        }

        market.News.RemoveAll(n => n.Date < today.AddDays(-KeepTitleDays));
        foreach (var news in market.News.Where(n => n.Body.Length > 0 && n.Date < today.AddDays(-KeepBodyDays)))
        {
            news.Body = "";
            news.Guide = "";
            news.Result = null;
        }
    }

    private static StockSeries FirstDay(Company company, SeededRandom random)
    {
        var stock = new StockSeries { Code = company.Code, Eps = company.Eps };
        foreach (var list in new[] { stock.Base, stock.Open, stock.High, stock.Low, stock.Close })
        {
            list.Add(company.Price);
        }

        stock.Volume.Add((int)(company.Shares * 0.35 * (0.7 + 0.6 * random.NextDouble())));
        return stock;
    }

    private static void Rescale(StockSeries stock, Company company)
    {
        var ratio = (double)company.Price / stock.Last;
        List<int> Scale(List<int> values) => values.Select(v => PriceRules.Round(v * ratio)).ToList();
        (stock.Base, stock.Open, stock.High, stock.Low, stock.Close) =
            (Scale(stock.Base), Scale(stock.Open), Scale(stock.High), Scale(stock.Low), Scale(stock.Close));
        stock.Eps = company.Eps;
        stock.Carry = 0;
    }

    private static DateOnly Previous(DateOnly date)
    {
        do
        {
            date = date.AddDays(-1);
        }
        while (!BusinessCalendar.IsBusinessDay(date));

        return date;
    }
}

public enum EventKind { Earnings, LastCumDividend, ExDividend }

public sealed record MarketEvent(DateOnly Date, Company Company, EventKind Kind);
