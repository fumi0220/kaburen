using System.Globalization;

namespace Kaburen.Core.Common.Accounts;

/// <summary>金額を読みやすい文字にする。</summary>
public static class YenFormat
{
    /// <summary>例：1,234,567円</summary>
    public static string Full(long yen) => yen.ToString("#,0", CultureInfo.InvariantCulture) + "円";

    /// <summary>例：100万円、1億円、1,234万円。1万円未満の端数があるときは Full と同じ形にする。</summary>
    public static string Short(long yen)
    {
        const long man = 10_000;
        const long oku = 100_000_000;

        if (yen < man || yen % man != 0)
        {
            return Full(yen);
        }

        var okuPart = yen / oku;
        var manPart = yen % oku / man;
        var text = okuPart > 0 ? okuPart.ToString("#,0", CultureInfo.InvariantCulture) + "億" : "";
        if (manPart > 0)
        {
            text += manPart.ToString("#,0", CultureInfo.InvariantCulture) + "万";
        }

        return text + "円";
    }
}
