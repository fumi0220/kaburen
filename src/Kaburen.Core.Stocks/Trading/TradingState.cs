namespace Kaburen.Core.Stocks.Trading;

public enum OrderSide { Buy, Sell }

/// <summary>注文の種類。成行：値段を決めない、指値：この値段より有利なら、逆指値：この値段まで動いたら成行で。</summary>
public enum OrderType { Market, Limit, Stop }

/// <summary>預り区分（口座の種類）。</summary>
public enum AccountType { Specific, General, Nisa }

public enum OrderStatus { Open, Filled, Cancelled, Expired, Rejected }

/// <summary>注文と口座の状態。まるごと保存する。</summary>
public sealed class TradingState
{
    public int NextId { get; set; } = 1;
    public List<Order> Orders { get; set; } = [];
    public List<Holding> Holdings { get; set; } = [];
    public List<Trade> Trades { get; set; } = [];
    public List<DividendRecord> Dividends { get; set; } = [];

    /// <summary>口座ごとの、今年の利益と納めた税金。</summary>
    public List<TaxLedger> Taxes { get; set; } = [];

    /// <summary>今年、NISAで買った金額。</summary>
    public int NisaYear { get; set; }
    public long NisaUsed { get; set; }

    /// <summary>今日の取引で起きたこと（約定・失効・配当など）。次の日に進むと入れ替わる。</summary>
    public List<string> Results { get; set; } = [];

    /// <summary>毎日の総資産とKABU指数。先頭は記録を始めた日。</summary>
    public DateOnly HistoryStart { get; set; }
    public List<long> AssetHistory { get; set; } = [];
    public List<double> IndexHistory { get; set; } = [];

    public IEnumerable<Order> OpenOrders => Orders.Where(o => o.Status == OrderStatus.Open);

    public Holding? Find(string code, AccountType account) => Holdings.Find(h => h.Code == code && h.Account == account);
}

/// <summary>注文1件。</summary>
public sealed class Order
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public OrderSide Side { get; set; }
    public OrderType Type { get; set; }

    /// <summary>指値・逆指値の値段。成行なら0。</summary>
    public int Price { get; set; }
    public int Shares { get; set; }
    public AccountType Account { get; set; }

    /// <summary>注文を出した日と、有効期限の日。</summary>
    public DateOnly PlacedOn { get; set; }
    public DateOnly ValidUntil { get; set; }

    /// <summary>単元未満株を、始値ではなく終値で約定させるか。</summary>
    public bool AtClose { get; set; }

    /// <summary>単元未満株を始値で買い、同じ日の終値で売るか。</summary>
    public bool SellSameDay { get; set; }

    /// <summary>買えたときに自動で出す損切りの逆指値。買値から何%下か（0なら出さない）。</summary>
    public int StopLossPercent { get; set; }

    /// <summary>自動で出された損切りの注文か。</summary>
    public bool IsAutoStop { get; set; }

    public List<string> Reasons { get; set; } = [];
    public string Memo { get; set; } = "";

    public OrderStatus Status { get; set; }

    /// <summary>約定・取消・失効した日。</summary>
    public DateOnly? ClosedOn { get; set; }
    public int FilledPrice { get; set; }

    /// <summary>約定しなかった理由。</summary>
    public string Note { get; set; } = "";

    /// <summary>単元未満株（1〜99株）の注文か。</summary>
    public bool IsOddLot => Shares < TradingDesk.Lot;
}

/// <summary>持っている株。同じ会社でも、預り区分ごとに分ける。</summary>
public sealed class Holding
{
    public string Code { get; set; } = "";
    public AccountType Account { get; set; }
    public int Shares { get; set; }

    /// <summary>買うのに使った金額の合計。</summary>
    public long Cost { get; set; }
    public DateOnly OpenedOn { get; set; }

    /// <summary>最初に買ったときの理由と、そのときのKABU指数。</summary>
    public List<string> Reasons { get; set; } = [];
    public double IndexAtOpen { get; set; }

    /// <summary>平均の取得単価。</summary>
    public double AveragePrice => (double)Cost / Shares;
}

/// <summary>約定の記録1件。</summary>
public sealed class Trade
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public string Code { get; set; } = "";
    public OrderSide Side { get; set; }
    public OrderType Type { get; set; }
    public AccountType Account { get; set; }
    public int Shares { get; set; }
    public int Price { get; set; }
    public List<string> Reasons { get; set; } = [];
    public string Memo { get; set; } = "";
    public bool IsAutoStop { get; set; }

    // ここから下は、売ったときだけ使う
    public long Cost { get; set; }

    /// <summary>引かれた税金。マイナスなら、前に引かれた分が戻ってきた金額。</summary>
    public long Tax { get; set; }
    public DateOnly? OpenedOn { get; set; }
    public List<string> BuyReasons { get; set; } = [];

    /// <summary>持っていた間のKABU指数の変化率。</summary>
    public double IndexChange { get; set; }

    /// <summary>利用者が書いた振り返り。</summary>
    public string Review { get; set; } = "";

    public long Amount => (long)Price * Shares;

    /// <summary>税金を引く前の損益。</summary>
    public long Profit => Amount - Cost;
    public double ProfitRate => Cost == 0 ? 0 : (double)Profit / Cost;
}

/// <summary>配当1回分。</summary>
public sealed class DividendRecord
{
    public string Code { get; set; } = "";
    public AccountType Account { get; set; }
    public int Shares { get; set; }
    public DateOnly PayOn { get; set; }
    public long Gross { get; set; }
    public long Tax { get; set; }
    public bool IsPaid { get; set; }
    public long Net => Gross - Tax;
}

public sealed class TaxLedger
{
    public AccountType Account { get; set; }
    public int Year { get; set; }
    public long Profit { get; set; }
    public long Tax { get; set; }
}
