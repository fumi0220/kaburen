using Kaburen.Core.Stocks.Data;

namespace Kaburen.Core.Stocks.Market;

/// <summary>AIが書き直したニュースの文章。</summary>
public sealed class NewsDraft
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
}

/// <summary>
/// 架空ニュースの文章を、AIに書き直させるための処理。
/// 株価への影響と「読み方」は NewsDesk が先に決めたものを使い、AIの文章では変えない。
/// </summary>
public static class NewsRewrite
{
    private static readonly string[] Banned = ["株価", "買い時", "売り時", "投資家", "http"];

    /// <summary>今夜のニュースのうち、書き直してよいもの。数字に意味がある決算と、噂は変えない。</summary>
    public static IReadOnlyList<NewsItem> Targets(MarketState market) =>
        market.News.Where(n => n.Date == market.Days[^1] && CanRewrite(n)).ToList();

    /// <summary>AIに渡す文章。入れるのは架空の会社とニュースだけ。</summary>
    public static string Describe(IEnumerable<NewsItem> news) => string.Join("\n\n", news.Select(n =>
    {
        var company = n.Code is null ? null : Companies.Get(n.Code);
        return $"id: {n.Id}\n種類: {(company is null ? "経済全体のニュース" : $"会社のニュース（{company.Name}。{company.Business}）")}\n見出し: {n.Title}\n本文: {n.Body}";
    }));

    /// <summary>問題のない文章なら差し替える。おかしければ元の文章のままにする。</summary>
    public static bool Apply(MarketState market, NewsDraft draft)
    {
        // もう予想したニュースは、読んだ後に文章が変わらないようにする
        if (market.News.Find(n => n.Id == draft.Id) is not { } news || !CanRewrite(news))
        {
            return false;
        }

        var (title, body) = ((draft.Title ?? "").Trim().TrimEnd('。'), (draft.Body ?? "").Trim().ReplaceLineEndings(""));
        var original = news.Title + news.Body;
        if (title.Length is < 8 or > 50 || body.Length is < 20 or > 220 || title.Contains('\n')
            || (news.Code is not null && !title.Contains(Companies.Get(news.Code).Name))
            || Banned.Any(w => (title + body).Contains(w) && !original.Contains(w)))
        {
            return false;
        }

        (news.OriginalTitle, news.Title, news.Body) = (news.Title, title, body);
        return true;
    }

    private static bool CanRewrite(NewsItem n) =>
        n.Kind is NewsKind.Business or NewsKind.Temporary or NewsKind.Economy
        && n is { OriginalTitle: null, Prediction: null, Result: null } && n.Body.Length > 0;
}
