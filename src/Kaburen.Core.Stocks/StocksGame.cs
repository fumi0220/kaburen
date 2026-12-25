using System.Text.Json.Serialization;
using Kaburen.Core.Common.Accounts;
using Kaburen.Core.Common.Calendar;

namespace Kaburen.Core.Stocks;

/// <summary>株式版のゲームの状態。まるごと保存する。株価・注文などは、作る回ごとに追加していく。</summary>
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

    /// <summary>新しいゲームを始める。</summary>
    public static StocksGame Start(long initialFunds, ulong seed)
    {
        if (Common.Accounts.InitialFunds.Validate(initialFunds) is { } error)
        {
            throw new ArgumentOutOfRangeException(nameof(initialFunds), error);
        }

        return new StocksGame
        {
            InitialFunds = initialFunds,
            Cash = initialFunds,
            Today = FirstDay,
            RandomState = seed,
        };
    }

    /// <summary>次の営業日に進む。</summary>
    public void AdvanceDay() => Today = BusinessCalendar.Next(Today);

    /// <summary>保存データとして正しいか。壊れたデータや書き換えられたデータを見分けるために使う。</summary>
    public bool IsValid() =>
        Common.Accounts.InitialFunds.Validate(InitialFunds) is null
        && Cash >= 0
        && Today >= FirstDay
        && BusinessCalendar.IsBusinessDay(Today);
}

/// <summary>JSON に変換するための情報（ビルドのときに自動で作られる）。</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(StocksGame))]
public sealed partial class StocksJsonContext : JsonSerializerContext;
