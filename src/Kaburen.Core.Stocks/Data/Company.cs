using Kaburen.Core.Common.Calendar;

namespace Kaburen.Core.Stocks.Data;

/// <summary>業種。4つの数字は、経済の動きが株価に与える影響の強さと向き（プラスなら追い風）。</summary>
/// <param name="Yen">円安になったとき。</param>
/// <param name="Rate">金利が上がったとき。</param>
/// <param name="Oil">燃料や原料が値上がりしたとき。</param>
/// <param name="Growth">景気が良くなったとき。</param>
public sealed record Sector(string Id, string Name, double Yen, double Rate, double Oil, double Growth, string Note);

/// <summary>架空の会社の情報（ゲームの途中で変わらないもの）。</summary>
/// <param name="Code">4桁の番号。架空のもの。</param>
/// <param name="Price">ゲームを始めたときの株価。</param>
/// <param name="Volatility">会社固有の1日の値動きの大きさ（0.01 = 1%）。</param>
/// <param name="Beta">市場全体が1%動いたとき、平均で何%動くか。</param>
/// <param name="Eps">1株あたりの年間利益（円）。赤字ならマイナス。</param>
/// <param name="Bps">1株あたりの純資産（円）。</param>
/// <param name="Dividend">1株あたりの年間配当（円）。年2回に分けて出す。</param>
/// <param name="Shares">発行済み株数（万株）。</param>
/// <param name="MonthShift">決算の月のずれ（0なら3月決算、1なら4月決算、2なら5月決算）。</param>
/// <param name="EarningsDay">決算を発表するおよその日。</param>
public sealed record Company(
    string Code, string Name, string SectorId, int Price,
    double Volatility, double Beta, double Eps, double Bps, int Dividend, int Shares,
    int MonthShift, int EarningsDay,
    string Business, string Strength, string Risk)
{
    /// <summary>1回分の配当（円）。</summary>
    public int DividendPerTime => Dividend / 2;

    /// <summary>この日の取引が終わった後に、決算を発表するか。</summary>
    public bool IsEarningsDay(DateOnly date)
    {
        // 3月決算の会社は、2月・5月・8月・11月に発表する
        if ((date.Month + 12 - MonthShift) % 3 != 2)
        {
            return false;
        }

        var target = new DateOnly(date.Year, date.Month, EarningsDay);
        return date == (BusinessCalendar.IsBusinessDay(target) ? target : BusinessCalendar.Next(target));
    }

    /// <summary>権利確定日（この日の株主名簿に載っている人が、配当を受け取れる）か。</summary>
    public bool IsRecordDate(DateOnly date) =>
        Dividend > 0
        && (date.Month + 12 - MonthShift) % 6 == 3
        && BusinessCalendar.Next(date).Month != date.Month;

    /// <summary>配当落ち日（権利確定日の1営業日前）か。この日に買っても、配当は受け取れない。</summary>
    public bool IsExDividendDate(DateOnly date) => IsRecordDate(BusinessCalendar.Next(date));

    /// <summary>権利付き最終日（権利確定日の2営業日前）か。この日の終わりに持っていれば、配当を受け取れる。</summary>
    public bool IsLastCumDividendDate(DateOnly date) => IsRecordDate(BusinessCalendar.AddBusinessDays(date, 2));
}
