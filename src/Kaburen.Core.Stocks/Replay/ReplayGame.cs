using System.Text.Json.Serialization;
using Kaburen.Core.Stocks.Market;
using Kaburen.Core.Stocks.Trading;

namespace Kaburen.Core.Stocks.Replay;

/// <summary>1社分の過去の株価（古い順）。並びはすべて Days と同じ数。Volume は百株。</summary>
public class PastPrices
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public List<DateOnly> Days { get; set; } = [];
    public List<int> Open { get; set; } = [];
    public List<int> High { get; set; } = [];
    public List<int> Low { get; set; } = [];
    public List<int> Close { get; set; } = [];
    public List<int> Volume { get; set; } = [];

    [JsonIgnore]
    public bool IsValid => Days.Count > 0
        && new[] { Open.Count, High.Count, Low.Count, Close.Count, Volume.Count }.All(n => n == Days.Count);
}

/// <summary>次の営業日の始値で行う売買の予約。</summary>
public sealed class ReplayOrder
{
    public OrderSide Side { get; set; }
    public int Shares { get; set; }
}

/// <summary>
/// 過去の実際の株価を、1日ずつ進めながら売買する練習。
/// 1社だけを扱い、注文は次の営業日の始値で約定する。税金・手数料・配当は計算しない。
/// </summary>
public sealed class ReplayGame
{
    public const long Funds = 1_000_000;

    /// <summary>始める前に見せておく日数。</summary>
    public const int LeadDays = 80;

    /// <summary>練習する日数。</summary>
    public const int PlayDays = 60;

    public PastPrices Prices { get; set; } = new();

    /// <summary>会社名と日付を、終わるまで隠すか。</summary>
    public bool IsBlind { get; set; }

    /// <summary>今日の位置。</summary>
    public int Today { get; set; } = LeadDays - 1;

    public long Cash { get; set; } = Funds;
    public int Shares { get; set; }

    /// <summary>持っている株を買った金額の合計。</summary>
    public long Cost { get; set; }

    public ReplayOrder? Order { get; set; }
    public List<Trade> Trades { get; set; } = [];

    [JsonIgnore] public int DaysLeft => Prices.Days.Count - 1 - Today;
    [JsonIgnore] public bool IsFinished => DaysLeft == 0;
    [JsonIgnore] public int Last => Prices.Close[Today];
    [JsonIgnore] public long Assets => Cash + (long)Shares * Last;
    [JsonIgnore] public double Rate => (double)Assets / Funds - 1;
    [JsonIgnore] public double? AveragePrice => Shares == 0 ? null : (double)Cost / Shares;

    /// <summary>最初の日の終値から今日までの、株価の変化率。売買しないで持ち続けた場合と比べるために使う。</summary>
    [JsonIgnore] public double HoldRate => (double)Last / Prices.Close[LeadDays - 1] - 1;

    /// <summary>期間を選んで始める。株価の日数が足りなければ null。</summary>
    /// <param name="pick">0以上、指定した数未満の乱数を返す。</param>
    public static ReplayGame? Start(PastPrices all, bool isBlind, Func<int, int> pick)
    {
        const int length = LeadDays + PlayDays;
        if (!all.IsValid || all.Days.Count < length)
        {
            return null;
        }

        // 使う期間だけを残す（保存するデータを必要な分だけにする）
        var from = pick(all.Days.Count - length + 1);
        return new ReplayGame
        {
            IsBlind = isBlind,
            Prices = new PastPrices
            {
                Code = all.Code, Name = all.Name, Days = all.Days.GetRange(from, length),
                Open = all.Open.GetRange(from, length), High = all.High.GetRange(from, length), Low = all.Low.GetRange(from, length),
                Close = all.Close.GetRange(from, length), Volume = all.Volume.GetRange(from, length),
            },
        };
    }

    /// <summary>注文できない理由。なければ null。</summary>
    public string? Check(OrderSide side, int shares) =>
        IsFinished ? "練習は終わっています。"
        : shares <= 0 ? "株数を入力してください。"
        : side == OrderSide.Sell && shares > Shares ? $"持っているのは{Shares:#,0}株です。"
        : side == OrderSide.Buy && (long)shares * Last > Cash ? $"現金が足りません。今の株価で買えるのは{Cash / Last:#,0}株までです。"
        : null;

    public void Place(OrderSide side, int shares)
    {
        if (Check(side, shares) is { } error)
        {
            throw new InvalidOperationException(error);
        }

        Order = new ReplayOrder { Side = side, Shares = shares };
    }

    /// <summary>1日進める。予約があれば、始値で約定する。</summary>
    public void Advance()
    {
        if (IsFinished)
        {
            return;
        }

        Today++;
        if (Order is not { } order)
        {
            return;
        }

        Order = null;
        var price = Prices.Open[Today];
        // 始値が上がって現金が足りなくなったら、買える分だけ買う
        var shares = order.Side == OrderSide.Buy ? (int)Math.Min(order.Shares, Cash / price) : order.Shares;
        if (shares == 0)
        {
            return;
        }

        var amount = (long)price * shares;
        var trade = new Trade { Code = Prices.Code, Date = Prices.Days[Today], Side = order.Side, Shares = shares, Price = price };
        if (order.Side == OrderSide.Buy)
        {
            Cash -= amount;
            Cost += amount;
            Shares += shares;
        }
        else
        {
            trade.Cost = (long)Math.Round((double)Cost * shares / Shares);
            Cash += amount;
            Cost -= trade.Cost;
            Shares -= shares;
        }

        Trades.Add(trade);
    }

    /// <summary>チャートに渡す、今日までの株価。先の値動きは入れない。</summary>
    public (MarketState Market, StockSeries Stock) Visible()
    {
        List<int> Until(List<int> values) => values.GetRange(0, Today + 1);
        var close = Until(Prices.Close);
        var stock = new StockSeries
        {
            Code = Prices.Code, Open = Until(Prices.Open), High = Until(Prices.High), Low = Until(Prices.Low), Close = close,
            Base = [Prices.Open[0], .. close.SkipLast(1)], Volume = Until(Prices.Volume),
        };
        return (new MarketState { Days = Prices.Days.GetRange(0, Today + 1), Stocks = [stock] }, stock);
    }

    /// <summary>保存されていた内容が、続きから使える形か。</summary>
    [JsonIgnore]
    public bool IsUsable => Prices is { IsValid: true } && Prices.Days.Count == LeadDays + PlayDays
        && Today >= LeadDays - 1 && Today < Prices.Days.Count && Shares >= 0 && Cash >= 0 && Trades is not null;
}

/// <summary>JSON に変換するための情報（ビルドのときに自動で作られる）。</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ReplayGame))]
public sealed partial class ReplayJsonContext : JsonSerializerContext;
