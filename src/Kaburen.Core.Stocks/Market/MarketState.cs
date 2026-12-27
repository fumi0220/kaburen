namespace Kaburen.Core.Stocks.Market;

/// <summary>架空市場の状態。まるごと保存する。株価の並びは、すべて Days と同じ順番・同じ数になる。</summary>
public sealed class MarketState
{
    /// <summary>株価を残しておく日数。古いものから消す。</summary>
    public const int MaxDays = 400;

    /// <summary>取引のあった日。最後が今日。</summary>
    public List<DateOnly> Days { get; set; } = [];

    /// <summary>KABU指数の終値（会社の大きさで重み付けした、市場全体の動き）。</summary>
    public List<double> Index { get; set; } = [];

    public List<StockSeries> Stocks { get; set; } = [];
    public List<NewsItem> News { get; set; } = [];

    /// <summary>まだ株価に反映しきっていない影響。</summary>
    public List<PriceEffect> Effects { get; set; } = [];

    /// <summary>まだ本当かどうか分からない噂。</summary>
    public List<PendingRumor> Rumors { get; set; } = [];

    public int NextNewsId { get; set; } = 1;

    /// <summary>ニュースの予想の回数と、当たった回数。</summary>
    public int PredictionCount { get; set; }
    public int PredictionHits { get; set; }

    public StockSeries? Find(string code) => Stocks.Find(s => s.Code == code);

    /// <summary>指数の前日比（0.01 = 1%）。</summary>
    public double IndexChange => Index.Count < 2 ? 0 : Index[^1] / Index[^2] - 1;
}

/// <summary>1社分の株価の記録と、変わっていく業績。</summary>
public sealed class StockSeries
{
    public string Code { get; set; } = "";
    public List<int> Open { get; set; } = [];
    public List<int> High { get; set; } = [];
    public List<int> Low { get; set; } = [];
    public List<int> Close { get; set; } = [];

    /// <summary>基準値段。ふつうは前日の終値。配当落ち日は、そこから配当を引いた値段。</summary>
    public List<int> Base { get; set; } = [];

    /// <summary>出来高（百株）。</summary>
    public List<int> Volume { get; set; } = [];

    /// <summary>1株あたりの年間利益。決算のたびに変わる。</summary>
    public double Eps { get; set; }

    /// <summary>値幅の上限・下限にかかって、反映しきれなかった動き。次の日に持ち越す。</summary>
    public double Carry { get; set; }

    /// <summary>今日の値動きの内訳（市場全体・同じ業種）。残りが会社固有の動き。</summary>
    public double MarketPart { get; set; }
    public double SectorPart { get; set; }

    public int Last => Close[^1];

    /// <summary>基準値段からの変化率（0.01 = 1%）。</summary>
    public double Change => ChangeAt(Close.Count - 1);

    public double ChangeAt(int i) => (double)Close[i] / Base[i] - 1;

    /// <summary>一日中、上限または下限の値段から動かなかった日か。</summary>
    public bool IsLockedAt(int i) => High[i] == Low[i] && High[i] != Base[i];
}

public enum NewsKind { Business, Temporary, Rumor, RumorResult, Earnings, Economy }

/// <summary>ニュース1件。夜に出て、次の営業日の株価に反映される。</summary>
public sealed class NewsItem
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public NewsKind Kind { get; set; }

    /// <summary>会社のニュースなら会社の番号。市場全体のニュースなら null。</summary>
    public string? Code { get; set; }

    public string Title { get; set; } = "";
    public string Body { get; set; } = "";

    /// <summary>AIが書き直したニュースの、元の見出し。書き直していなければ null。</summary>
    public string? OriginalTitle { get; set; }

    /// <summary>答え合わせで見せる「読み方」。</summary>
    public string Guide { get; set; } = "";

    /// <summary>利用者の予想。1：上がる、0：動かない、-1：下がる、null：予想していない。</summary>
    public int? Prediction { get; set; }

    /// <summary>翌営業日の結果。まだ分からないときは null。</summary>
    public NewsResult? Result { get; set; }
}

/// <summary>ニュースの翌営業日の値動き（0.01 = 1%）。</summary>
public sealed class NewsResult
{
    /// <summary>「動かない」とみなす幅（上下1%）。</summary>
    public const double FlatWidth = 0.01;

    public double Open { get; set; }
    public double Close { get; set; }
    public double Market { get; set; }
    public double Sector { get; set; }

    public double Own => Close - Market - Sector;
    public int Direction => Close > FlatWidth ? 1 : Close < -FlatWidth ? -1 : 0;
}

/// <summary>株価への影響。最初の日の始値に Gap、その後 Days 日間は毎日 Daily だけ動かす。</summary>
public sealed class PriceEffect
{
    /// <summary>対象の会社の番号。業種全体なら null。</summary>
    public string? Code { get; set; }
    public string? SectorId { get; set; }
    public double Gap { get; set; }
    public double Daily { get; set; }
    public int Days { get; set; }
}

public sealed class PendingRumor
{
    public string Code { get; set; } = "";
    public int DaysLeft { get; set; }
    public double Gap { get; set; }
    public string Topic { get; set; } = "";
}
