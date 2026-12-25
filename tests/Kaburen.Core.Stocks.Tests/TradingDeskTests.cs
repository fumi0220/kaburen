using Kaburen.Core.Stocks.Market;
using Kaburen.Core.Stocks.Trading;

namespace Kaburen.Core.Stocks.Tests;

public class TradingDeskTests
{
    private const string Code = "1101"; // あさぎり自動車（2,400円、配当は1回42円）

    private static StocksGame NewGame(long funds = 1_000_000) => StocksGame.Start(funds, seed: 1);

    private static Order Draft(StocksGame game, OrderSide side = OrderSide.Buy, OrderType type = OrderType.Market, int shares = 100,
        int price = 0, AccountType account = AccountType.Specific) => new()
        {
            Code = Code, Side = side, Type = type, Shares = shares, Price = price, Account = account,
            ValidUntil = TradingDesk.ValidForDay(game.Today), Reasons = ["ニュースを見て"],
        };

    /// <summary>市場を1日進めた後、対象の会社の値動きだけを決めた値に差し替えて、約定の処理をする。</summary>
    private static void Advance(StocksGame game, int open, int high, int low, int close, string code = Code)
    {
        var random = new Common.Random.SeededRandom(1);
        MarketEngine.Step(game.Market, random);
        game.Today = game.Market.Days[^1];
        var stock = game.Market.Find(code)!;
        // 高値と安値が同じだと「一日中動かない日」とみなされるため、1円だけ広げる
        (high, low) = high == low ? (high + 1, low - 1) : (high, low);
        (stock.Open[^1], stock.High[^1], stock.Low[^1], stock.Close[^1]) = (open, high, low, close);
        TradingDesk.Settle(game);
    }

    private static StockSeries Day(int basePrice, int open, int high, int low, int close) =>
        new() { Code = Code, Base = [basePrice], Open = [open], High = [high], Low = [low], Close = [close], Volume = [1] };

    // ---------- 約定する値段 ----------

    [Theory]
    // 基準2,400、始値2,420、高値2,460、安値2,380、終値2,450 の日
    [InlineData(OrderSide.Buy, OrderType.Market, 0, 2_420)]
    [InlineData(OrderSide.Buy, OrderType.Limit, 2_430, 2_420)] // 始値のほうが安い → 始値
    [InlineData(OrderSide.Buy, OrderType.Limit, 2_400, 2_400)] // 途中で届く → 指値
    [InlineData(OrderSide.Buy, OrderType.Limit, 2_379, null)]  // 届かない
    [InlineData(OrderSide.Sell, OrderType.Limit, 2_410, 2_420)]
    [InlineData(OrderSide.Sell, OrderType.Limit, 2_460, 2_460)]
    [InlineData(OrderSide.Sell, OrderType.Limit, 2_461, null)]
    [InlineData(OrderSide.Sell, OrderType.Stop, 2_390, 2_390)]
    [InlineData(OrderSide.Sell, OrderType.Stop, 2_379, null)]
    [InlineData(OrderSide.Buy, OrderType.Stop, 2_450, 2_450)]
    [InlineData(OrderSide.Buy, OrderType.Stop, 2_461, null)]
    public void 注文の種類ごとに約定する値段が決まる(OrderSide side, OrderType type, int price, int? expected)
    {
        var order = new Order { Side = side, Type = type, Price = price, Shares = 100 };

        Assert.Equal(expected, TradingDesk.FillPrice(order, Day(2_400, 2_420, 2_460, 2_380, 2_450)));
    }

    [Fact]
    public void 逆指値は始値が通り過ぎていると指定より不利な値段になる()
    {
        var order = new Order { Side = OrderSide.Sell, Type = OrderType.Stop, Price = 2_300, Shares = 100 };

        Assert.Equal(2_150, TradingDesk.FillPrice(order, Day(2_400, 2_150, 2_200, 2_100, 2_180)));
    }

    [Fact]
    public void 単元未満株は始値か終値で約定する()
    {
        var day = Day(2_400, 2_420, 2_460, 2_380, 2_450);

        Assert.Equal(2_420, TradingDesk.FillPrice(new Order { Shares = 5 }, day));
        Assert.Equal(2_450, TradingDesk.FillPrice(new Order { Shares = 5, AtClose = true }, day));
    }

    [Fact]
    public void ストップ高のまま動かない日は買えず売ることはできる()
    {
        var day = Day(2_400, 2_900, 2_900, 2_900, 2_900);

        Assert.Null(TradingDesk.FillPrice(new Order { Side = OrderSide.Buy, Shares = 100 }, day));
        Assert.Equal(2_900, TradingDesk.FillPrice(new Order { Side = OrderSide.Sell, Shares = 100 }, day));
    }

    // ---------- 買いと売り、税金 ----------

    [Fact]
    public void 買うと現金が減り売ると利益と税金が計算される()
    {
        var game = NewGame();
        TradingDesk.Place(game, Draft(game));
        Advance(game, 2_400, 2_420, 2_390, 2_410);

        Assert.Equal(760_000, game.Cash);
        Assert.Equal(1_001_000, TradingDesk.TotalAssets(game));

        TradingDesk.Place(game, Draft(game, OrderSide.Sell));
        Advance(game, 2_500, 2_520, 2_490, 2_510);

        // 利益 10,000円 × 20.315% = 2,031.5円 → 2,031円
        var trade = game.Trading.Trades[^1];
        Assert.Equal(10_000, trade.Profit);
        Assert.Equal(2_031, trade.Tax);
        Assert.Equal(760_000 + 250_000 - 2_031, game.Cash);
        Assert.Empty(game.Trading.Holdings);
    }

    [Fact]
    public void 同じ年に損が出ると前に引かれた税金が戻る()
    {
        var game = NewGame();
        BuyAndSell(game, 2_400, 2_500); // +10,000円
        BuyAndSell(game, 2_400, 2_360); // −4,000円

        // 利益の合計は6,000円。税金は 1,218円なので、2,031 − 1,218 = 813円が戻る
        Assert.Equal(-813, game.Trading.Trades[^1].Tax);
        Assert.Equal(1_000_000 + 6_000 - 1_218, game.Cash);
    }

    [Fact]
    public void NISAでは税金がかからず損をしてもほかの税金は戻らない()
    {
        var game = NewGame();
        BuyAndSell(game, 2_400, 2_500, AccountType.Nisa);
        Assert.Equal(1_010_000, game.Cash);
        Assert.Equal(240_000, game.Trading.NisaUsed);

        BuyAndSell(game, 2_400, 2_500);
        BuyAndSell(game, 2_400, 2_300, AccountType.Nisa);
        Assert.Equal(0, game.Trading.Trades[^1].Tax);
        Assert.Equal(2_031, game.Trading.Taxes.Single().Tax);
    }

    [Fact]
    public void 一部だけ売ると取得にかかった金額を株数で分ける()
    {
        var game = NewGame();
        TradingDesk.Place(game, Draft(game));
        Advance(game, 2_400, 2_400, 2_400, 2_400);
        TradingDesk.Place(game, Draft(game, shares: 200));
        Advance(game, 2_430, 2_430, 2_430, 2_430);

        // (240,000 + 486,000) ÷ 300株 = 2,420円
        Assert.Equal(2_420, game.Trading.Holdings.Single().AveragePrice);

        TradingDesk.Place(game, Draft(game, OrderSide.Sell));
        Advance(game, 2_450, 2_450, 2_450, 2_450);
        Assert.Equal(3_000, game.Trading.Trades[^1].Profit);
        Assert.Equal(200, game.Trading.Holdings.Single().Shares);
        Assert.Equal(484_000, game.Trading.Holdings.Single().Cost);
    }

    [Fact]
    public void 単元未満株を始値で買い同じ日の終値で売れる()
    {
        var game = NewGame(100_000);
        var order = Draft(game, shares: 10);
        order.SellSameDay = true;
        TradingDesk.Place(game, order);
        Advance(game, 2_400, 2_460, 2_390, 2_450);

        // 50円 × 10株 = 500円の利益。税金は101円
        Assert.Equal(100_000 + 500 - 101, game.Cash);
        Assert.Empty(game.Trading.Holdings);
        Assert.Equal(2, game.Trading.Trades.Count);
    }

    [Fact]
    public void 損切りを予約すると買った後に逆指値が出て下がると売れる()
    {
        var game = NewGame();
        var order = Draft(game);
        order.StopLossPercent = 8;
        TradingDesk.Place(game, order);
        Advance(game, 2_400, 2_420, 2_100, 2_300);

        // 買った日の安値では売らない。2,400円の8%下は2,208円
        var stop = game.Trading.OpenOrders.Single();
        Assert.Equal(2_208, stop.Price);
        Assert.True(stop.IsAutoStop);

        Advance(game, 2_290, 2_300, 2_200, 2_250);
        Assert.Equal(2_208, game.Trading.Trades[^1].Price);
        Assert.Empty(game.Trading.Holdings);
        Assert.Empty(game.Trading.OpenOrders);
    }

    // ---------- 期間・訂正・取消 ----------

    [Fact]
    public void 当日中の注文は次の営業日で失効し今週中は金曜日まで有効()
    {
        var game = NewGame(); // 1月4日（月）の夜
        Assert.Equal(new DateOnly(2027, 1, 5), TradingDesk.ValidForDay(game.Today));
        Assert.Equal(new DateOnly(2027, 1, 8), TradingDesk.ValidForWeek(game.Today));
        Assert.Equal(new DateOnly(2027, 1, 15), TradingDesk.ValidForWeek(new DateOnly(2027, 1, 8)));
        Assert.Equal(new DateOnly(2027, 1, 25), TradingDesk.LastValidDate(game.Today));

        TradingDesk.Place(game, Draft(game, type: OrderType.Limit, price: 2_000));
        var weekly = Draft(game, type: OrderType.Limit, price: 2_010);
        weekly.ValidUntil = TradingDesk.ValidForWeek(game.Today);
        TradingDesk.Place(game, weekly);

        Advance(game, 2_400, 2_420, 2_390, 2_400);
        Assert.Equal(OrderStatus.Expired, game.Trading.Orders[0].Status);
        Assert.Equal(OrderStatus.Open, game.Trading.Orders[1].Status);
        for (var i = 0; i < 3; i++)
        {
            Advance(game, 2_400, 2_420, 2_390, 2_400);
        }

        Assert.Equal(OrderStatus.Expired, game.Trading.Orders[1].Status);
        Assert.Equal(1_000_000, game.Cash);
    }

    [Fact]
    public void 訂正と取消ができ押さえていた資金が変わる()
    {
        var game = NewGame();
        TradingDesk.Place(game, Draft(game, type: OrderType.Limit, price: 2_300));
        var id = game.Trading.OpenOrders.Single().Id;
        Assert.Equal(770_000, TradingDesk.BuyingPower(game));

        Assert.Null(TradingDesk.Amend(game, id, 2_200, 200, TradingDesk.ValidForWeek(game.Today)));
        Assert.Equal(560_000, TradingDesk.BuyingPower(game));
        Assert.Contains("足りません", TradingDesk.Amend(game, id, 2_200, 500, TradingDesk.ValidForWeek(game.Today)));
        Assert.Contains("切り替えられません", TradingDesk.Amend(game, id, 2_200, 50, TradingDesk.ValidForWeek(game.Today)));

        Assert.True(TradingDesk.Cancel(game, id));
        Assert.Equal(1_000_000, TradingDesk.BuyingPower(game));
        Assert.False(TradingDesk.Cancel(game, id));
        Assert.NotNull(TradingDesk.Amend(game, id, 2_200, 100, TradingDesk.ValidForDay(game.Today)));
    }

    // ---------- 受け付けない注文 ----------

    [Theory]
    [InlineData(0, OrderType.Market, 0, "1以上")]
    [InlineData(150, OrderType.Market, 0, "100株の倍数")]
    [InlineData(50, OrderType.Limit, 2_400, "成行でしか")]
    [InlineData(100, OrderType.Limit, 0, "値段を入力")]
    [InlineData(100, OrderType.Limit, 3_001, "5円刻み")]
    [InlineData(100, OrderType.Stop, 2_400, "より高い値段")]
    [InlineData(400, OrderType.Market, 0, "足りません")]
    public void 受け付けられない買い注文は理由を返す(int shares, OrderType type, int price, string expected)
    {
        var game = NewGame();

        Assert.Contains(expected, TradingDesk.Validate(game, Draft(game, type: type, shares: shares, price: price)));
    }

    [Fact]
    public void 成行の買いは値幅の上限で資金を確認する()
    {
        // 上限は2,900円。29万円あれば買え、28万円では買えない
        Assert.Null(TradingDesk.Validate(NewGame(290_000), Draft(NewGame(290_000))));
        Assert.Contains("10,000円足りません", TradingDesk.Validate(NewGame(280_000), Draft(NewGame(280_000))));
    }

    [Fact]
    public void 持っていない株や注文に出している株は売れない()
    {
        var game = NewGame();
        Assert.Contains("0株まで", TradingDesk.Validate(game, Draft(game, OrderSide.Sell)));

        TradingDesk.Place(game, Draft(game));
        Advance(game, 2_400, 2_400, 2_400, 2_400);
        TradingDesk.Place(game, Draft(game, OrderSide.Sell, OrderType.Stop, price: 2_200));
        Assert.Contains("取り消すと", TradingDesk.Validate(game, Draft(game, OrderSide.Sell)));
        Assert.Contains("低い値段", TradingDesk.Validate(game, Draft(game, OrderSide.Sell, OrderType.Stop, price: 2_400)));
        // 預り区分が違う株も売れない
        Assert.Contains("0株まで", TradingDesk.Validate(game, Draft(game, OrderSide.Sell, account: AccountType.Nisa)));
    }

    [Fact]
    public void 期間は15営業日までで成行は当日中だけ()
    {
        var game = NewGame();
        var order = Draft(game, type: OrderType.Limit, price: 2_300);
        order.ValidUntil = TradingDesk.LastValidDate(game.Today);
        Assert.Null(TradingDesk.Validate(game, order));
        order.ValidUntil = new DateOnly(2027, 1, 26);
        Assert.Contains("15営業日", TradingDesk.Validate(game, order));

        var market = Draft(game);
        market.ValidUntil = TradingDesk.ValidForWeek(game.Today);
        Assert.Contains("当日中", TradingDesk.Validate(game, market));
    }

    [Fact]
    public void NISAは年240万円まで()
    {
        var game = NewGame(10_000_000);

        Assert.Null(TradingDesk.Validate(game, Draft(game, type: OrderType.Limit, shares: 1_000, price: 2_400, account: AccountType.Nisa)));
        Assert.Contains("成長投資枠", TradingDesk.Validate(game, Draft(game, type: OrderType.Limit, shares: 1_100, price: 2_400, account: AccountType.Nisa)));
    }

    // ---------- 配当 ----------

    [Fact]
    public void 権利付き最終日に持っていると税引き後の配当が後で入金される()
    {
        var game = NewGame();
        while (game.Today < new DateOnly(2027, 3, 25))
        {
            game.AdvanceDay();
        }

        // 権利付き最終日は3月29日（月）。26日（金）に買って持っておく
        game.Market.Find(Code)!.Close[^1] = 2_400;
        TradingDesk.Place(game, Draft(game));
        TradingDesk.Place(game, Draft(game, shares: 10, account: AccountType.Nisa));
        Advance(game, 2_400, 2_400, 2_400, 2_400);
        Assert.Empty(game.Trading.Dividends);
        Advance(game, 2_400, 2_400, 2_400, 2_400);

        // 特定：42円 × 100株 = 4,200円、税金853円。NISA：420円、税金なし
        Assert.Equal([3_347L, 420L], game.Trading.Dividends.Select(d => d.Net));

        var cash = game.Cash;
        for (var i = 0; i < 60; i++)
        {
            game.AdvanceDay();
        }

        Assert.Equal(cash + 3_767, game.Cash);
        Assert.All(game.Trading.Dividends, d => Assert.True(d.IsPaid));
    }

    [Fact]
    public void 売買を続けても現金はマイナスにならず記録の数が揃う()
    {
        for (ulong seed = 1; seed <= 5; seed++)
        {
            var game = StocksGame.Start(1_000_000, seed);
            var random = new Common.Random.SeededRandom(seed);
            for (var day = 0; day < 250; day++)
            {
                foreach (var stock in game.Market.Stocks)
                {
                    var order = new Order
                    {
                        Code = stock.Code, Side = (OrderSide)random.NextInt(0, 2), Type = (OrderType)random.NextInt(0, 3),
                        Shares = random.NextDouble() < 0.4 ? random.NextInt(1, 100) : 100 * random.NextInt(1, 4),
                        Price = PriceRules.Round(stock.Last * (0.94 + 0.12 * random.NextDouble())),
                        Account = (AccountType)random.NextInt(0, 3), ValidUntil = TradingDesk.ValidForDay(game.Today),
                        StopLossPercent = random.Pick(TradingDesk.StopLossChoices), AtClose = random.NextDouble() < 0.3,
                        SellSameDay = random.NextDouble() < 0.3,
                    };
                    if (random.NextDouble() < 0.3 && TradingDesk.Validate(game, order) is null)
                    {
                        TradingDesk.Place(game, order);
                    }
                }

                game.AdvanceDay();
                Assert.True(game.Cash >= 0);
                Assert.True(TradingDesk.BuyingPower(game) <= game.Cash);
            }

            Assert.True(game.IsValid());
            Assert.True(game.Trading.Trades.Count > 50);
            Assert.Equal(251, game.Trading.AssetHistory.Count);

            // 初期資金 ＋ 売却の損益 − 税金 ＋ 入金された配当 ＋ 含み損益 ＝ 総資産
            var unrealized = TradingDesk.HoldingsValue(game) - game.Trading.Holdings.Sum(h => h.Cost);
            var sold = game.Trading.Trades.Where(t => t.Side == OrderSide.Sell).Sum(t => t.Profit - t.Tax);
            var dividends = game.Trading.Dividends.Where(d => d.IsPaid).Sum(d => d.Net);
            Assert.Equal(1_000_000 + sold + dividends + unrealized, TradingDesk.TotalAssets(game));
        }
    }

    private static void BuyAndSell(StocksGame game, int buy, int sell, AccountType account = AccountType.Specific)
    {
        game.Market.Find(Code)!.Close[^1] = 2_400;
        TradingDesk.Place(game, Draft(game, account: account));
        Advance(game, buy, buy, buy, buy);
        TradingDesk.Place(game, Draft(game, OrderSide.Sell, account: account));
        Advance(game, sell, sell, sell, sell);
    }
}
