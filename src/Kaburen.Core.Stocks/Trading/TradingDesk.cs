using Kaburen.Core.Common.Accounts;
using Kaburen.Core.Common.Calendar;
using Kaburen.Core.Stocks.Data;
using Kaburen.Core.Stocks.Market;

namespace Kaburen.Core.Stocks.Trading;

/// <summary>注文の確認と受け付け、約定、口座の計算を行う。</summary>
public static class TradingDesk
{
    /// <summary>売買の単位（100株）。</summary>
    public const int Lot = 100;

    /// <summary>期間を指定するときの最長の営業日数。</summary>
    public const int MaxOrderDays = 15;

    /// <summary>1回の注文の上限（株）。打ち間違いを防ぐ。</summary>
    public const int MaxShares = 1_000_000;

    /// <summary>NISAの成長投資枠で、1年に買える金額。</summary>
    public const long NisaYearlyLimit = 2_400_000;

    /// <summary>売却益と配当の税率。所得税など15.315%と住民税5%の合計（国税庁 No.1330、No.1463）。</summary>
    public const decimal TaxRate = 0.20315m;

    /// <summary>配当を受け取るまでの営業日数（およそ3カ月）。</summary>
    private const int DividendWaitDays = 60;

    /// <summary>終わった注文を残しておく件数。</summary>
    private const int KeepClosedOrders = 200;

    public static IReadOnlyList<int> StopLossChoices { get; } = [0, 5, 8, 10, 15];

    public static IReadOnlyList<string> BuyReasons { get; } =
        ["ニュースを見て", "決算が良かった", "割安だと思った", "上昇の流れに乗る", "下がったところを買う", "配当がほしい", "分散のため", "なんとなく"];

    public static IReadOnlyList<string> SellReasons { get; } =
        ["利益を確定する", "損切り", "買った理由がなくなった", "決算の前に避ける", "別の株に替える", "現金を増やす", "なんとなく"];

    // ---------- 口座の計算 ----------

    /// <summary>持っている株の、今の値段での合計。</summary>
    public static long HoldingsValue(StocksGame game) => game.Trading.Holdings.Sum(h => ValueOf(game, h));

    public static long ValueOf(StocksGame game, Holding holding) => (long)game.Market.Find(holding.Code)!.Last * holding.Shares;

    public static long TotalAssets(StocksGame game) => game.Cash + HoldingsValue(game);

    /// <summary>買い注文のために押さえている金額。</summary>
    public static long ReservedCash(StocksGame game, int? exceptOrderId = null) =>
        game.Trading.OpenOrders.Where(o => o.Side == OrderSide.Buy && o.Id != exceptOrderId).Sum(o => RequiredCash(game, o));

    /// <summary>買付余力。新しく買うために使える金額。</summary>
    public static long BuyingPower(StocksGame game, int? exceptOrderId = null) => game.Cash - ReservedCash(game, exceptOrderId);

    /// <summary>
    /// 買い注文に必要な金額。値段が決まっていない注文は、次の営業日の値幅の上限で計算する。
    /// </summary>
    public static long RequiredCash(StocksGame game, Order order)
    {
        if (order.Side == OrderSide.Sell)
        {
            return 0;
        }

        var price = order.Type == OrderType.Limit ? order.Price : Math.Max(order.Price, NextRange(game, order.Code).High);
        return (long)price * order.Shares;
    }

    /// <summary>売れる株数。すでに出している売り注文の分は除く。</summary>
    public static int SellableShares(StocksGame game, string code, AccountType account, int? exceptOrderId = null) =>
        (game.Trading.Find(code, account)?.Shares ?? 0)
        - game.Trading.OpenOrders.Where(o => o.Side == OrderSide.Sell && o.Code == code && o.Account == account && o.Id != exceptOrderId)
            .Sum(o => o.Shares);

    /// <summary>次の営業日に動ける値段の範囲。</summary>
    public static (int Low, int High) NextRange(StocksGame game, string code)
    {
        var company = Companies.Get(code);
        var last = game.Market.Find(code)!.Last;
        return PriceRules.DailyRange(company.IsLastCumDividendDate(game.Today) ? Math.Max(1, last - company.DividendPerTime) : last);
    }

    // ---------- 期間 ----------

    /// <summary>当日中：次の営業日の取引だけ有効。</summary>
    public static DateOnly ValidForDay(DateOnly today) => BusinessCalendar.Next(today);

    /// <summary>今週中：次の営業日がある週の金曜日まで。</summary>
    public static DateOnly ValidForWeek(DateOnly today)
    {
        var next = BusinessCalendar.Next(today);
        return next.AddDays(DayOfWeek.Friday - next.DayOfWeek);
    }

    public static DateOnly LastValidDate(DateOnly today) => BusinessCalendar.AddBusinessDays(today, MaxOrderDays);

    // ---------- 注文 ----------

    /// <summary>注文を確認する。受け付けられないときは理由を返し、問題がなければ null を返す。</summary>
    /// <param name="amending">訂正する元の注文。新しい注文なら null。</param>
    public static string? Validate(StocksGame game, Order order, Order? amending = null)
    {
        if (Companies.Find(order.Code) is null || game.Market.Find(order.Code) is not { } stock)
        {
            return "この会社の株は注文できません。";
        }

        if (order.Shares < 1)
        {
            return "株数を1以上で入力してください。";
        }

        if (order.Shares > MaxShares)
        {
            return $"1回に注文できるのは{MaxShares:#,0}株までです。";
        }

        if (order.Shares > Lot && order.Shares % Lot != 0)
        {
            return "株数は100株の倍数か、1〜99株（単元未満株）で入力してください。";
        }

        if (order.IsOddLot && order.Type != OrderType.Market)
        {
            return "単元未満株は、成行でしか注文できません。";
        }

        if (order.Type != OrderType.Market)
        {
            if (order.Price < 1)
            {
                return "値段を入力してください。";
            }

            if (!PriceRules.IsOnTick(order.Price))
            {
                return $"この値段は{PriceRules.TickSize(order.Price)}円刻みで入力してください（例：{PriceRules.Round(order.Price):#,0}円）。";
            }
        }

        if (order.Type == OrderType.Stop && order.Side == OrderSide.Sell && order.Price >= stock.Last)
        {
            return $"売りの逆指値は、今の株価（{stock.Last:#,0}円）より低い値段にします。";
        }

        if (order.Type == OrderType.Stop && order.Side == OrderSide.Buy && order.Price <= stock.Last)
        {
            return $"買いの逆指値は、今の株価（{stock.Last:#,0}円）より高い値段にします。";
        }

        if (!BusinessCalendar.IsBusinessDay(order.ValidUntil) || order.ValidUntil <= game.Today || order.ValidUntil > LastValidDate(game.Today))
        {
            return $"期間は、次の営業日から{MaxOrderDays}営業日後までの営業日にしてください。";
        }

        if (order.Type == OrderType.Market && order.ValidUntil != ValidForDay(game.Today))
        {
            return "成行の期間は「当日中」だけです。";
        }

        if (order.Side == OrderSide.Sell)
        {
            var sellable = SellableShares(game, order.Code, order.Account, amending?.Id);
            if (order.Shares > sellable)
            {
                var hasOther = game.Trading.OpenOrders.Any(o => o.Side == OrderSide.Sell && o.Code == order.Code && o.Account == order.Account && o != amending);
                return $"売れるのは{sellable:#,0}株までです。" + (hasOther ? "出している売り注文（損切りの予約など）を取り消すと、売れる株数が増えます。" : "");
            }

            return null;
        }

        var shortage = RequiredCash(game, order) - BuyingPower(game, amending?.Id);
        if (shortage > 0)
        {
            return $"買付余力が{YenFormat.Full(shortage)}足りません。"
                + (order.Type == OrderType.Market ? "成行は、値幅の上限で買うことになっても足りるように計算します。" : "")
                + (order.IsOddLot ? "株数を減らしてください。" : "株数を減らすか、指値で買う値段を下げてください。");
        }

        if (order.Account == AccountType.Nisa)
        {
            var reserved = game.Trading.OpenOrders.Where(o => o.Side == OrderSide.Buy && o.Account == AccountType.Nisa && o != amending).Sum(o => RequiredCash(game, o));
            var used = game.Trading.NisaYear == ValidForDay(game.Today).Year ? game.Trading.NisaUsed : 0;
            if (used + reserved + RequiredCash(game, order) > NisaYearlyLimit)
            {
                return $"NISAの成長投資枠（年{YenFormat.Short(NisaYearlyLimit)}）を超えます。今年はあと{YenFormat.Full(Math.Max(0, NisaYearlyLimit - used - reserved))}です。";
            }
        }

        return null;
    }

    /// <summary>注文を受け付ける。Validate で確認済みの注文だけを渡す。</summary>
    public static void Place(StocksGame game, Order order)
    {
        if (Validate(game, order) is { } error)
        {
            throw new InvalidOperationException(error);
        }

        order.Id = game.Trading.NextId++;
        order.PlacedOn = game.Today;
        order.Status = OrderStatus.Open;
        order.SellSameDay &= order is { IsOddLot: true, Side: OrderSide.Buy, AtClose: false };
        order.AtClose &= order.IsOddLot;
        if (order.Side == OrderSide.Sell || order.IsOddLot)
        {
            order.StopLossPercent = 0;
        }

        if (order.Type == OrderType.Market)
        {
            order.Price = 0;
        }

        game.Trading.Orders.Add(order);
    }

    /// <summary>約定前の注文の値段・株数・期間を変える。変えられないときは理由を返す。</summary>
    public static string? Amend(StocksGame game, int orderId, int price, int shares, DateOnly validUntil)
    {
        if (game.Trading.OpenOrders.FirstOrDefault(o => o.Id == orderId) is not { } order)
        {
            return "この注文は、もう訂正できません。";
        }

        var changed = new Order
        {
            Code = order.Code, Side = order.Side, Type = order.Type, Account = order.Account,
            Price = order.Type == OrderType.Market ? 0 : price, Shares = shares, ValidUntil = validUntil,
        };
        if (changed.IsOddLot != order.IsOddLot)
        {
            return "100株単位の注文と単元未満株の注文は、訂正で切り替えられません。取り消してから、出し直してください。";
        }

        if (Validate(game, changed, order) is { } error)
        {
            return error;
        }

        (order.Price, order.Shares, order.ValidUntil) = (changed.Price, shares, validUntil);
        return null;
    }

    public static bool Cancel(StocksGame game, int orderId)
    {
        if (game.Trading.OpenOrders.FirstOrDefault(o => o.Id == orderId) is not { } order)
        {
            return false;
        }

        Close(game, order, OrderStatus.Cancelled, order.IsAutoStop ? "損切りの予約を取り消しました" : "");
        return true;
    }

    // ---------- 1日の取引 ----------

    /// <summary>市場が1日進んだ後に呼ぶ。条件を満たした注文を約定させ、配当と税金を計算する。</summary>
    public static void Settle(StocksGame game)
    {
        var trading = game.Trading;
        trading.Results.Clear();

        // 先に売り注文を処理する（売ったお金を、同じ日の買い注文に使えるようにするため）
        foreach (var order in trading.OpenOrders.OrderByDescending(o => o.Side).ThenBy(o => o.Id).ToList())
        {
            if (order.Status == OrderStatus.Open)
            {
                Execute(game, order);
            }
        }

        RecordDividends(game);
        PayDividends(game);

        var closed = trading.Orders.Where(o => o.Status != OrderStatus.Open).ToList();
        if (closed.Count > KeepClosedOrders)
        {
            var remove = closed.Take(closed.Count - KeepClosedOrders).ToHashSet();
            trading.Orders.RemoveAll(remove.Contains);
        }

        trading.AssetHistory.Add(TotalAssets(game));
        trading.IndexHistory.Add(game.Market.Index[^1]);
    }

    /// <summary>注文が今日の値動きで約定するときの値段。約定しないときは null。</summary>
    public static int? FillPrice(Order order, StockSeries stock)
    {
        int open = stock.Open[^1], high = stock.High[^1], low = stock.Low[^1], close = stock.Close[^1];

        // 一日中、上限（または下限）の値段のままだった日は、買い（または売り）が殺到していて順番が回ってこない
        if (stock.IsLockedAt(stock.Close.Count - 1) && order.Side == OrderSide.Buy == close > stock.Base[^1])
        {
            return null;
        }

        return (order.Type, order.Side) switch
        {
            (OrderType.Market, _) => order.AtClose ? close : open,
            // 始値がすでに条件より有利なら、始値で約定する
            (OrderType.Limit, OrderSide.Buy) => open <= order.Price ? open : low <= order.Price ? order.Price : null,
            (OrderType.Limit, OrderSide.Sell) => open >= order.Price ? open : high >= order.Price ? order.Price : null,
            // 始値がすでに条件を通り過ぎていれば、指定より不利な始値で約定する
            (OrderType.Stop, OrderSide.Sell) => open <= order.Price ? open : low <= order.Price ? order.Price : null,
            (OrderType.Stop, OrderSide.Buy) => open >= order.Price ? open : high >= order.Price ? order.Price : null,
            _ => null,
        };
    }

    private static void Execute(StocksGame game, Order order)
    {
        var name = Companies.Get(order.Code).Name;
        var stock = game.Market.Find(order.Code)!;
        if (FillPrice(order, stock) is not { } price)
        {
            if (game.Today >= order.ValidUntil)
            {
                var isLocked = stock.IsLockedAt(stock.Close.Count - 1);
                Close(game, order, OrderStatus.Expired, isLocked ? "注文が殺到して順番が回ってきませんでした" : "期間中に条件を満たしませんでした");
                game.Trading.Results.Add($"{name}の{Describe(order)}は失効しました。{order.Note}。"
                    + (order.IsAutoStop ? "損切りの予約がなくなったので、必要なら出し直してください。" : ""));
            }

            return;
        }

        if (order.Side == OrderSide.Buy)
        {
            Buy(game, order, price, name);
        }
        else
        {
            var holding = game.Trading.Find(order.Code, order.Account);
            if (holding is null || holding.Shares < order.Shares)
            {
                Close(game, order, OrderStatus.Rejected, "売る株が足りませんでした");
                return;
            }

            Fill(game, order, price);
            Sell(game, holding, order, price, name);
        }
    }

    private static void Buy(StocksGame game, Order order, int price, string name)
    {
        var trading = game.Trading;
        var amount = (long)price * order.Shares;
        if (amount > game.Cash)
        {
            Close(game, order, OrderStatus.Rejected, "資金が足りませんでした");
            trading.Results.Add($"{name}の{Describe(order)}は、資金が足りず約定しませんでした。");
            return;
        }

        Fill(game, order, price);
        game.Cash -= amount;
        if (order.Account == AccountType.Nisa)
        {
            if (trading.NisaYear != game.Today.Year)
            {
                (trading.NisaYear, trading.NisaUsed) = (game.Today.Year, 0);
            }

            trading.NisaUsed += amount;
        }

        if (trading.Find(order.Code, order.Account) is not { } holding)
        {
            holding = new Holding
            {
                Code = order.Code, Account = order.Account, OpenedOn = game.Today,
                Reasons = order.Reasons, IndexAtOpen = game.Market.Index[^1],
            };
            trading.Holdings.Add(holding);
        }

        holding.Shares += order.Shares;
        holding.Cost += amount;
        trading.Trades.Add(NewTrade(game, order, price));
        trading.Results.Add($"{name}を{order.Shares:#,0}株、{price:#,0}円で買いました（{YenFormat.Full(amount)}）。");

        if (order.StopLossPercent > 0)
        {
            var stopPrice = PriceRules.Round(price * (1 - order.StopLossPercent / 100.0));
            trading.Orders.Add(new Order
            {
                Id = trading.NextId++, Code = order.Code, Side = OrderSide.Sell, Type = OrderType.Stop, Price = stopPrice,
                Shares = order.Shares, Account = order.Account, PlacedOn = game.Today, ValidUntil = LastValidDate(game.Today),
                IsAutoStop = true, Reasons = ["損切り"],
            });
            trading.Results.Add($"{name}の損切りの逆指値（{stopPrice:#,0}円）を出しました。");
        }

        if (order.SellSameDay)
        {
            var close = game.Market.Find(order.Code)!.Last;
            var exit = new Order
            {
                Id = trading.NextId++, Code = order.Code, Side = OrderSide.Sell, Shares = order.Shares, Account = order.Account,
                PlacedOn = order.PlacedOn, ValidUntil = order.ValidUntil, AtClose = true, Reasons = ["同じ日の終値で売る予約"], Memo = order.Memo,
            };
            trading.Orders.Add(exit);
            Fill(game, exit, close);
            Sell(game, holding, exit, close, name);
        }
    }

    private static void Sell(StocksGame game, Holding holding, Order order, int price, string name)
    {
        var trading = game.Trading;
        var trade = NewTrade(game, order, price);
        // 一部だけ売るときは、取得にかかった金額を株数の割合で分ける
        trade.Cost = order.Shares == holding.Shares ? holding.Cost : (long)Math.Round((decimal)holding.Cost * order.Shares / holding.Shares);
        trade.OpenedOn = holding.OpenedOn;
        trade.BuyReasons = holding.Reasons;
        trade.IndexChange = holding.IndexAtOpen > 0 ? game.Market.Index[^1] / holding.IndexAtOpen - 1 : 0;
        trade.Tax = TaxOnSale(game, order.Account, trade.Profit);

        game.Cash += trade.Amount - trade.Tax;
        holding.Shares -= order.Shares;
        holding.Cost -= trade.Cost;
        if (holding.Shares == 0)
        {
            trading.Holdings.Remove(holding);
        }

        trading.Trades.Add(trade);
        var tax = trade.Tax > 0 ? $"、税金{YenFormat.Full(trade.Tax)}" : trade.Tax < 0 ? $"、戻ってきた税金{YenFormat.Full(-trade.Tax)}" : "";
        trading.Results.Add($"{name}を{order.Shares:#,0}株、{price:#,0}円で売りました（{(trade.Profit >= 0 ? "利益" : "損失")}{YenFormat.Full(Math.Abs(trade.Profit))}{tax}）。");
    }

    /// <summary>
    /// 売ったときの税金。その年の利益の合計で計算し直すので、損が出ると、前に引かれた税金が戻る。
    /// </summary>
    private static long TaxOnSale(StocksGame game, AccountType account, long profit)
    {
        if (account == AccountType.Nisa)
        {
            return 0;
        }

        var ledger = game.Trading.Taxes.Find(t => t.Account == account);
        if (ledger is null)
        {
            ledger = new TaxLedger { Account = account };
            game.Trading.Taxes.Add(ledger);
        }

        if (ledger.Year != game.Today.Year)
        {
            (ledger.Year, ledger.Profit, ledger.Tax) = (game.Today.Year, 0, 0);
        }

        ledger.Profit += profit;
        var total = TaxOn(ledger.Profit);
        var difference = total - ledger.Tax;
        ledger.Tax = total;
        return difference;
    }

    /// <summary>利益にかかる税金（1円未満は切り捨て）。</summary>
    public static long TaxOn(long profit) => profit <= 0 ? 0 : (long)Math.Floor(profit * TaxRate);

    private static void RecordDividends(StocksGame game)
    {
        foreach (var holding in game.Trading.Holdings)
        {
            var company = Companies.Get(holding.Code);
            if (!company.IsLastCumDividendDate(game.Today))
            {
                continue;
            }

            var gross = (long)company.DividendPerTime * holding.Shares;
            var record = new DividendRecord
            {
                Code = holding.Code, Account = holding.Account, Shares = holding.Shares, Gross = gross,
                Tax = holding.Account == AccountType.Nisa ? 0 : TaxOn(gross),
                PayOn = BusinessCalendar.AddBusinessDays(game.Today, DividendWaitDays),
            };
            game.Trading.Dividends.Add(record);
            game.Trading.Results.Add($"{company.Name}の配当{YenFormat.Full(record.Net)}（税引き後）を受け取る権利を得ました。約3カ月後に入金されます。");
        }
    }

    private static void PayDividends(StocksGame game)
    {
        foreach (var record in game.Trading.Dividends.Where(d => !d.IsPaid && d.PayOn <= game.Today))
        {
            record.IsPaid = true;
            game.Cash += record.Net;
            game.Trading.Results.Add($"{Companies.Get(record.Code).Name}の配当{YenFormat.Full(record.Net)}が入金されました。");
        }
    }

    // ---------- 文字にする ----------

    public static string NameOf(OrderType type) => type switch { OrderType.Limit => "指値", OrderType.Stop => "逆指値", _ => "成行" };

    public static string NameOf(OrderSide side) => side == OrderSide.Buy ? "現物買" : "現物売";

    public static string NameOf(AccountType account) => account switch
    {
        AccountType.Nisa => "NISA預り",
        AccountType.General => "一般預り",
        _ => "特定預り",
    };

    /// <summary>注文の値段の説明。例：指値 2,400円、成行（終値）</summary>
    public static string DescribePrice(Order order) => order.Type != OrderType.Market
        ? $"{NameOf(order.Type)} {order.Price:#,0}円"
        : order.IsOddLot ? order.AtClose ? "成行（終値）" : "成行（始値）" : "成行";

    private static string Describe(Order order) => (order.Side == OrderSide.Buy ? "買い注文" : "売り注文") + $"（{order.Shares:#,0}株、{DescribePrice(order)}）";

    private static void Fill(StocksGame game, Order order, int price)
    {
        order.FilledPrice = price;
        Close(game, order, OrderStatus.Filled, "");
    }

    private static void Close(StocksGame game, Order order, OrderStatus status, string note) =>
        (order.Status, order.ClosedOn, order.Note) = (status, game.Today, note);

    private static Trade NewTrade(StocksGame game, Order order, int price) => new()
    {
        Id = order.Id, Date = game.Today, Code = order.Code, Side = order.Side, Type = order.Type, Account = order.Account,
        Shares = order.Shares, Price = price, Reasons = order.Reasons, Memo = order.Memo, IsAutoStop = order.IsAutoStop,
    };
}
