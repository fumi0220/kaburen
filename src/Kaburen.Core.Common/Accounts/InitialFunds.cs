namespace Kaburen.Core.Common.Accounts;

/// <summary>初期資金の選択肢と、入力できる範囲のルール（設計書 3.2(5)、9章 No.13）。</summary>
public static class InitialFunds
{
    /// <summary>入力の単位（1万円）。</summary>
    public const long Unit = 10_000;

    /// <summary>下限（10万円）。</summary>
    public const long Minimum = 100_000;

    /// <summary>上限（1億円）。</summary>
    public const long Maximum = 100_000_000;

    /// <summary>初期値（100万円）。</summary>
    public const long Default = 1_000_000;

    /// <summary>ボタンで選べる金額（円）。</summary>
    public static IReadOnlyList<long> Choices { get; } =
        [100_000, 300_000, 500_000, 1_000_000, 3_000_000, 10_000_000];

    /// <summary>金額（円）を確認する。問題がなければ null、あれば理由の文章を返す。</summary>
    public static string? Validate(long yen)
    {
        if (yen < Minimum)
        {
            return "初期資金は10万円以上にしてください。";
        }

        if (yen > Maximum)
        {
            return "初期資金は1億円以下にしてください。";
        }

        if (yen % Unit != 0)
        {
            return "初期資金は1万円単位で入力してください。";
        }

        return null;
    }

    /// <summary>
    /// 「万円」単位で入力された文字を、円に変換して確認する。
    /// 全角の数字や桁区切りのカンマも受け付ける。
    /// </summary>
    /// <returns>金額（円）と、受け付けられない理由。理由が null なら問題なし。</returns>
    public static (long Yen, string? Error) ParseManYen(string? text)
    {
        // NFKC で正規化すると、全角の「１２０」や「，」が半角になる
        var normalized = (text ?? "").Normalize(System.Text.NormalizationForm.FormKC).Replace(",", "").Trim();

        if (normalized.Length == 0)
        {
            return (0, "金額を入力してください。");
        }

        // 「-5」や「10.5」も数字以外の文字を含むため、ここで受け付けない
        if (!normalized.All(char.IsAsciiDigit))
        {
            return (0, "金額は1万円単位の数字だけで入力してください（例：120）。");
        }

        // 桁が多すぎる入力は、計算があふれる前に「上限を超えている」と判断する
        if (!long.TryParse(normalized, out var manYen) || manYen > Maximum / Unit)
        {
            return (0, Validate(Maximum + Unit));
        }

        var yen = manYen * Unit;
        return (yen, Validate(yen));
    }
}
