using Kaburen.Core.Common.Random;
using Kaburen.Core.Stocks.Data;

namespace Kaburen.Core.Stocks.Market;

/// <summary>夜のニュースを作り、次の日からの株価への影響を登録する。</summary>
/// <remarks>影響の大きさはここで先に決め、文章とは切り離している（設計書 3.2(4) の公平さのため）。</remarks>
internal static class NewsDesk
{
    /// <summary>一晩に出すニュースの上限（決算が多い夜を除く）。</summary>
    private const int MaxPerNight = 4;

    public static void Publish(MarketState market, SeededRandom random)
    {
        var today = market.Days[^1];
        var tonight = new List<NewsItem>();

        foreach (var stock in market.Stocks)
        {
            if (Companies.Get(stock.Code).IsEarningsDay(today))
            {
                tonight.Add(Earnings(market, stock, random));
            }
        }

        tonight.AddRange(ResolveRumors(market, random));

        if (tonight.Count < MaxPerNight && random.NextDouble() < 0.22)
        {
            tonight.Add(Economy(market, random));
        }

        // 会社のニュース。同じ会社に続けて出ないようにする
        var recent = market.News.Where(n => n.Code is not null && n.Date >= today.AddDays(-7)).Select(n => n.Code!)
            .Concat(tonight.Where(n => n.Code is not null).Select(n => n.Code!))
            .Concat(market.Rumors.Select(r => r.Code))
            .ToHashSet();
        foreach (var chance in new[] { 0.75, 0.45 })
        {
            var candidates = market.Stocks.Where(s => !recent.Contains(s.Code)).ToList();
            if (tonight.Count >= MaxPerNight || candidates.Count == 0 || random.NextDouble() >= chance)
            {
                continue;
            }

            var stock = random.Pick(candidates);
            recent.Add(stock.Code);
            tonight.Add(CompanyNews(market, Companies.Get(stock.Code), random));
        }

        foreach (var item in tonight)
        {
            item.Id = market.NextNewsId++;
            item.Date = today;
            market.News.Add(item);
        }
    }

    private static NewsItem CompanyNews(MarketState market, Company company, SeededRandom random)
    {
        var isGood = random.NextDouble() < 0.5;
        var sign = isGood ? 1 : -1;
        // 値動きの大きい会社ほど、ニュースにも大きく反応する
        var scale = 0.65 + company.Volatility / 0.013 * 0.35;
        var kind = random.NextDouble();

        if (kind < 0.55)
        {
            var text = PickFresh(market, company, (isGood ? NewsTexts.Good : NewsTexts.Bad)[company.SectorId], random);
            var gap = sign * (0.025 + 0.03 * random.NextDouble()) * scale;
            // 続きやすい材料：最初の動きの後も、同じ向きに少しずつ動く
            market.Effects.Add(new PriceEffect { Code = company.Code, Gap = gap, Daily = gap * 0.10, Days = 6 });
            var stock = market.Find(company.Code)!;
            stock.Eps += Math.Abs(stock.Eps) * sign * 0.04;
            return Create(NewsKind.Business, company, text.Title, text.Body,
                $"{(isGood ? "好材料" : "悪材料")}で、影響が続きやすい種類です。{text.Reason}"
                + "最初の反応の後も、同じ向きに動きやすくなります。ただし、始値ですでに大きく動いた後は、追いかけると不利になることがあります。");
        }

        if (kind < 0.85)
        {
            var text = PickFresh(market, company, isGood ? NewsTexts.TemporaryGood : NewsTexts.TemporaryBad, random);
            var gap = sign * (0.018 + 0.022 * random.NextDouble()) * scale;
            // 一時的な材料：数日かけて、元の水準に戻っていく
            market.Effects.Add(new PriceEffect { Code = company.Code, Gap = gap, Daily = -gap * 0.14, Days = 6 });
            return Create(NewsKind.Temporary, company, text.Title, text.Body,
                $"{(isGood ? "上がりやすい" : "下がりやすい")}材料ですが、一時的になりやすい種類です。{text.Reason}"
                + $"最初に{(isGood ? "上がっても、その後は下がって" : "下がっても、その後は上がって")}元に戻ることがよくあります。");
        }

        var topic = random.Pick(isGood ? NewsTexts.RumorTopicsGood : NewsTexts.RumorTopicsBad);
        var rumorGap = sign * (0.025 + 0.025 * random.NextDouble()) * scale;
        market.Effects.Add(new PriceEffect { Code = company.Code, Gap = rumorGap });
        market.Rumors.Add(new PendingRumor
        {
            Code = company.Code, Topic = topic, Gap = rumorGap, DaysLeft = random.NextInt(4, 11),
        });
        return Create(NewsKind.Rumor, company, "{0}に「" + topic + "」の観測",
            "関係者の話として、一部で伝えられた。会社は「発表したものではない」としている。",
            $"まだ噂の段階です。本当なら{(isGood ? "好材料" : "悪材料")}ですが、後で会社が発表することも、否定することもあります。"
            + $"否定されると、{(isGood ? "上がった分より大きく下がる" : "下がった分を取り戻して上がる")}ことがあります。出どころを確かめるまでは、大きく賭けないのが基本です。");
    }

    /// <summary>同じ会社で最近使っていない文章を選ぶ。すべて使っていたら、その中から選ぶ。</summary>
    private static NewsText PickFresh(MarketState market, Company company, NewsText[] texts, SeededRandom random)
    {
        var used = market.News.Where(n => n.Code == company.Code).Select(n => n.OriginalTitle ?? n.Title).ToHashSet();
        var fresh = texts.Where(t => !used.Contains(string.Format(t.Title, company.Name))).ToArray();
        return random.Pick(fresh.Length > 0 ? fresh : texts);
    }

    private static List<NewsItem> ResolveRumors(MarketState market, SeededRandom random)
    {
        var results = new List<NewsItem>();
        foreach (var rumor in market.Rumors.ToList())
        {
            if (--rumor.DaysLeft > 0)
            {
                continue;
            }

            market.Rumors.Remove(rumor);
            var company = Companies.Get(rumor.Code);
            var wasGood = rumor.Gap > 0;
            if (random.NextDouble() < 0.5)
            {
                market.Effects.Add(new PriceEffect { Code = rumor.Code, Gap = rumor.Gap * 0.35, Daily = rumor.Gap * 0.06, Days = 5 });
                results.Add(Create(NewsKind.RumorResult, company, "{0}、「" + rumor.Topic + "」を正式に発表",
                    "以前から伝えられていた内容を、会社が正式に認めた。",
                    $"噂が本当だった場合です。株価は噂の時点で先に{(wasGood ? "上がって" : "下がって")}いるため、正式な発表での動きは小さめになりがちです。"
                    + "すでに知られていることが株価に含まれている状態を「織り込み済み」と言います。"));
            }
            else
            {
                market.Effects.Add(new PriceEffect { Code = rumor.Code, Gap = -rumor.Gap * 1.4 });
                results.Add(Create(NewsKind.RumorResult, company, "{0}、「" + rumor.Topic + "」の報道を否定",
                    "会社は「そのような事実はない」と発表した。",
                    $"噂が否定された場合です。噂で{(wasGood ? "買った人が一斉に売るため、大きく下がりやすく" : "売った人が買い戻すため、上がりやすく")}なります。"
                    + "噂だけで売買すると、こうした急な動きに巻き込まれます。"));
            }
        }

        return results;
    }

    private static NewsItem Earnings(MarketState market, StockSeries stock, SeededRandom random)
    {
        var company = Companies.Get(stock.Code);
        var surprise = random.NextGaussian();            // 市場の予想との差
        var growth = 0.05 + 0.10 * random.NextGaussian(); // 前の年と比べた利益の伸び
        var runUp = RunUp(market, stock);

        // 予想との差で動く。発表前に上がりすぎていると、その分だけ下がりやすい
        var gap = Math.Clamp(surprise * 0.035 * (0.7 + company.Volatility / 0.013 * 0.5) - Math.Max(0, runUp) * 0.35, -0.25, 0.25);
        market.Effects.Add(new PriceEffect { Code = company.Code, Gap = gap, Daily = surprise * 0.002, Days = 5 });
        stock.Eps += Math.Max(5, Math.Abs(stock.Eps)) * Math.Clamp(growth, -0.3, 0.3) / 4;

        var isUp = growth >= 0;
        var percent = Math.Max(1, (int)Math.Round(Math.Abs(growth) * 100));
        var versus = surprise > 0.35 ? "市場の予想を上回った" : surprise < -0.35 ? "市場の予想を下回った" : "市場の予想とほぼ同じだった";
        var guide = "決算は、良し悪しではなく「市場の予想との差」で動きます。"
            + (surprise > 0.35 ? "今回は予想を上回っており、上がりやすい結果です。" : surprise < -0.35 ? "今回は予想を下回っており、下がりやすい結果です。" : "今回は予想どおりで、これだけなら大きくは動きにくい結果です。");
        if (runUp > 0.08)
        {
            guide += "ただし、発表前の1カ月で市場全体より大きく上がっていました。期待が先に株価に含まれていると、良い決算でも売られることがあります（材料出尽くし）。";
        }
        else if (isUp && surprise < -0.35)
        {
            guide += "利益が増えていても、もっと増えると期待されていれば、株価は下がります。";
        }
        else if (!isUp && surprise > 0.35)
        {
            guide += "利益が減っていても、もっと悪いと思われていれば、株価は上がります。";
        }

        return Create(NewsKind.Earnings, company, "{0}が決算を発表。利益は前の年より" + percent + "%" + (isUp ? "増加" : "減少"),
            $"利益は{versus}。", guide);
    }

    /// <summary>直近20日間で、市場全体よりどれだけ上がったか。</summary>
    internal static double RunUp(MarketState market, StockSeries stock)
    {
        var n = stock.Close.Count;
        return n <= 20 ? 0 : (double)stock.Close[^1] / stock.Close[n - 21] - market.Index[^1] / market.Index[n - 21];
    }

    private static NewsItem Economy(MarketState market, SeededRandom random)
    {
        var text = random.Pick(NewsTexts.Economy);
        var strength = 0.8 + 0.6 * random.NextDouble();
        foreach (var sector in Companies.Sectors)
        {
            var effect = text.Yen * sector.Yen + text.Rate * sector.Rate + text.Oil * sector.Oil + text.Growth * sector.Growth;
            var gap = (effect * 0.016 + text.Market) * strength;
            market.Effects.Add(new PriceEffect { SectorId = sector.Id, Gap = gap, Daily = effect * 0.0008, Days = 4 });
        }

        return new NewsItem { Kind = NewsKind.Economy, Title = text.Title, Body = text.Body, Guide = text.Guide };
    }

    private static NewsItem Create(NewsKind kind, Company company, string title, string body, string guide) => new()
    {
        Kind = kind,
        Code = company.Code,
        Title = string.Format(title, company.Name),
        Body = body,
        Guide = guide,
    };
}
