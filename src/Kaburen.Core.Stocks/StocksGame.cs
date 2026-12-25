using System.Text.Json;
using System.Text.Json.Serialization;
using Kaburen.Core.Common.Accounts;
using Kaburen.Core.Common.Calendar;
using Kaburen.Core.Common.Persistence;
using Kaburen.Core.Common.Random;
using Kaburen.Core.Stocks.Market;
using Kaburen.Core.Stocks.Trading;

namespace Kaburen.Core.Stocks;

/// <summary>株式版のゲームの状態。まるごと保存する。</summary>
public sealed class StocksGame
{
    /// <summary>ゲームの最初の日（架空の日付。月曜日）。</summary>
    public static readonly DateOnly FirstDay = new(2027, 1, 4);

    /// <summary>初期資金（円）。ゲームの途中では変えない。</summary>
    public long InitialFunds { get; set; }

    /// <summary>現金（円）。</summary>
    public long Cash { get; set; }

    /// <summary>今日の日付。画面は「この日の取引が終わった夜」を表す。</summary>
    public DateOnly Today { get; set; }

    /// <summary>乱数の状態。保存しておくと、続きから同じ展開になる。</summary>
    public ulong RandomState { get; set; }

    public MarketState Market { get; set; } = new();

    /// <summary>注文と口座。</summary>
    public TradingState Trading { get; set; } = new();

    /// <summary>お気に入りの会社の番号。</summary>
    public List<string> Favorites { get; set; } = [];

    /// <summary>達成したミッションの名前。</summary>
    public List<string> Missions { get; set; } = [];

    /// <summary>ほかの記録からは分からない操作をしたことの目印（ミッションの判定に使う）。</summary>
    public List<string> Marks { get; set; } = [];

    /// <summary>新しいゲームを始める。</summary>
    public static StocksGame Start(long initialFunds, ulong seed)
    {
        if (Common.Accounts.InitialFunds.Validate(initialFunds) is { } error)
        {
            throw new ArgumentOutOfRangeException(nameof(initialFunds), error);
        }

        var game = new StocksGame { InitialFunds = initialFunds, Cash = initialFunds, Today = FirstDay, RandomState = seed };
        game.CreateMarket();
        game.StartHistory();
        return game;
    }

    /// <summary>今日を最後の日とする市場を作る。</summary>
    internal void CreateMarket()
    {
        var random = new SeededRandom(RandomState);
        Market = MarketEngine.Create(random, Today);
        RandomState = random.State;
    }

    /// <summary>総資産とKABU指数の記録を、今日から始める。</summary>
    internal void StartHistory()
    {
        Trading.HistoryStart = Today;
        Trading.AssetHistory = [TradingDesk.TotalAssets(this)];
        Trading.IndexHistory = [Market.Index[^1]];
    }

    /// <summary>次の営業日に進む。</summary>
    public void AdvanceDay()
    {
        var random = new SeededRandom(RandomState);
        MarketEngine.Step(Market, random);
        RandomState = random.State;
        Today = Market.Days[^1];
        TradingDesk.Settle(this);
    }

    /// <summary>まとめて進めるときに止まる日か（取引の結果が出た、または、気にしている会社にニュースが出た）。</summary>
    public bool HasNewsToCheck() =>
        Trading.Results.Count > 0
        || Market.News.Any(n => n.Date == Today && n.Code is not null
            && (Favorites.Contains(n.Code) || Trading.Holdings.Any(h => h.Code == n.Code)));

    /// <summary>保存データとして正しいか。壊れたデータや書き換えられたデータを見分けるために使う。</summary>
    public bool IsValid() =>
        Common.Accounts.InitialFunds.Validate(InitialFunds) is null
        && Cash >= 0
        && Today >= FirstDay
        && BusinessCalendar.IsBusinessDay(Today)
        && Market is { Days: { Count: > 1 } days, Index: { } index, Stocks: { } stocks }
        && days[^1] == Today
        && index.Count == days.Count
        && Trading is { Orders: { } orders, Holdings: { } holdings, Trades: not null, Dividends: not null, AssetHistory.Count: > 0 }
        && Trading.AssetHistory.Count == Trading.IndexHistory.Count
        && holdings.All(h => h.Shares > 0 && h.Cost >= 0 && stocks.Exists(s => s.Code == h.Code))
        && orders.All(o => o.Shares > 0 && stocks.Exists(s => s.Code == o.Code))
        && stocks.All(s => Data.Companies.Find(s.Code) is not null
            && new[] { s.Base, s.Open, s.High, s.Low, s.Close, s.Volume }.All(l => l.Count == days.Count && l.All(v => v > 0)));
}

/// <summary>保存形式の版番号と、古い版から直す処理。</summary>
public static class StocksSaveFormat
{
    /// <summary>1：土台だけの版、2：架空市場を追加した版、3：注文と口座を追加した版。</summary>
    public const int Version = 3;

    public static IReadOnlyList<ISaveMigration> Migrations { get; } = [new AddMarket(), new AddTrading()];

    /// <summary>版1のデータに市場を加える。資金と日付はそのまま引き継ぐ。</summary>
    private sealed class AddMarket : GameMigration
    {
        public override int FromVersion => 1;
        protected override void Change(StocksGame game) => game.CreateMarket();
    }

    /// <summary>版2のデータに、総資産の記録を加える。</summary>
    private sealed class AddTrading : GameMigration
    {
        public override int FromVersion => 2;
        protected override void Change(StocksGame game) => game.StartHistory();
    }

    /// <summary>ゲームのデータを読み、直してから書き戻す処理の共通部分。</summary>
    private abstract class GameMigration : ISaveMigration
    {
        public abstract int FromVersion { get; }

        protected abstract void Change(StocksGame game);

        public void Apply(IDictionary<string, string> data)
        {
            if (!data.TryGetValue(StocksModule.GameKey, out var json))
            {
                return;
            }

            try
            {
                if (JsonSerializer.Deserialize(json, StocksJsonContext.Default.StocksGame) is { } game
                    && game.Today >= StocksGame.FirstDay && BusinessCalendar.IsBusinessDay(game.Today))
                {
                    Change(game);
                    data[StocksModule.GameKey] = JsonSerializer.Serialize(game, StocksJsonContext.Default.StocksGame);
                }
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException)
            {
                // 壊れたデータはそのまま残し、読み込むときの処理に任せる
            }
        }
    }
}

/// <summary>JSON に変換するための情報（ビルドのときに自動で作られる）。</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault)]
[JsonSerializable(typeof(StocksGame))]
public sealed partial class StocksJsonContext : JsonSerializerContext;
