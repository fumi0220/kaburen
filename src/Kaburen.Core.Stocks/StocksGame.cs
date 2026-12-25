using System.Text.Json;
using System.Text.Json.Serialization;
using Kaburen.Core.Common.Accounts;
using Kaburen.Core.Common.Calendar;
using Kaburen.Core.Common.Persistence;
using Kaburen.Core.Common.Random;
using Kaburen.Core.Stocks.Market;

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

    /// <summary>お気に入りの会社の番号。</summary>
    public List<string> Favorites { get; set; } = [];

    /// <summary>新しいゲームを始める。</summary>
    public static StocksGame Start(long initialFunds, ulong seed)
    {
        if (Common.Accounts.InitialFunds.Validate(initialFunds) is { } error)
        {
            throw new ArgumentOutOfRangeException(nameof(initialFunds), error);
        }

        var game = new StocksGame { InitialFunds = initialFunds, Cash = initialFunds, Today = FirstDay, RandomState = seed };
        game.CreateMarket();
        return game;
    }

    /// <summary>今日を最後の日とする市場を作る。</summary>
    internal void CreateMarket()
    {
        var random = new SeededRandom(RandomState);
        Market = MarketEngine.Create(random, Today);
        RandomState = random.State;
    }

    /// <summary>次の営業日に進む。</summary>
    public void AdvanceDay()
    {
        var random = new SeededRandom(RandomState);
        MarketEngine.Step(Market, random);
        RandomState = random.State;
        Today = Market.Days[^1];
    }

    /// <summary>今夜、お気に入りの会社にニュースが出たか。まとめて進めるときに止まる目印にする。</summary>
    public bool HasNewsToCheck() => Market.News.Any(n => n.Date == Today && n.Code is not null && Favorites.Contains(n.Code));

    /// <summary>保存データとして正しいか。壊れたデータや書き換えられたデータを見分けるために使う。</summary>
    public bool IsValid() =>
        Common.Accounts.InitialFunds.Validate(InitialFunds) is null
        && Cash >= 0
        && Today >= FirstDay
        && BusinessCalendar.IsBusinessDay(Today)
        && Market is { Days: { Count: > 1 } days, Index: { } index, Stocks: { } stocks }
        && days[^1] == Today
        && index.Count == days.Count
        && stocks.All(s => Data.Companies.Find(s.Code) is not null
            && new[] { s.Base, s.Open, s.High, s.Low, s.Close, s.Volume }.All(l => l.Count == days.Count && l.All(v => v > 0)));
}

/// <summary>保存形式の版番号と、古い版から直す処理。</summary>
public static class StocksSaveFormat
{
    /// <summary>1：土台だけの版、2：架空市場を追加した版。</summary>
    public const int Version = 2;

    public static IReadOnlyList<ISaveMigration> Migrations { get; } = [new AddMarket()];

    /// <summary>版1のデータに市場を加える。資金と日付はそのまま引き継ぐ。</summary>
    private sealed class AddMarket : ISaveMigration
    {
        public int FromVersion => 1;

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
                    game.CreateMarket();
                    data[StocksModule.GameKey] = JsonSerializer.Serialize(game, StocksJsonContext.Default.StocksGame);
                }
            }
            catch (JsonException)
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
