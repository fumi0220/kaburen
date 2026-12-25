using System.Globalization;

namespace Kaburen.Web.Components;

/// <summary>数字や日付を、画面用の文字にする。</summary>
public static class Show
{
    public static string Price(double yen) => yen.ToString("#,0", CultureInfo.InvariantCulture) + "円";

    /// <summary>例：+1.25%、−0.80%、0.00%</summary>
    public static string Percent(double ratio, int digits = 2)
    {
        var value = Math.Round(ratio * 100, digits);
        return Sign(value) + Math.Abs(value).ToString("F" + digits, CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>例：+1,200円、−350円、0円</summary>
    public static string Difference(long yen) => Sign(yen) + Math.Abs(yen).ToString("#,0", CultureInfo.InvariantCulture) + "円";

    public static string Number(double value, int digits) => value.ToString("#,0." + new string('0', digits), CultureInfo.InvariantCulture);

    /// <summary>値上がりは赤系、値下がりは青系にするためのクラス名。</summary>
    public static string Color(double value) => value > 0 ? "up" : value < 0 ? "down" : "";

    /// <summary>例：1/11（月）</summary>
    public static string Day(DateOnly date) =>
        $"{date.Month}/{date.Day}（{"日月火水木金土"[(int)date.DayOfWeek]}）";

    private static string Sign(double value) => value > 0 ? "+" : value < 0 ? "−" : "";
}
