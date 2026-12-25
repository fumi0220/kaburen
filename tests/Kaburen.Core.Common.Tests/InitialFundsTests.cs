using Kaburen.Core.Common.Accounts;

namespace Kaburen.Core.Common.Tests;

public class InitialFundsTests
{
    [Theory]
    [InlineData(100_000)]      // 下限（10万円）
    [InlineData(1_000_000)]    // 初期値（100万円）
    [InlineData(100_000_000)]  // 上限（1億円）
    public void 範囲内の金額は受け付ける(long yen)
    {
        Assert.Null(InitialFunds.Validate(yen));
    }

    [Theory]
    [InlineData(0, "10万円以上")]
    [InlineData(90_000, "10万円以上")]
    [InlineData(-1_000_000, "10万円以上")]
    [InlineData(100_010_000, "1億円以下")]
    [InlineData(1_005_000, "1万円単位")]
    public void 範囲外の金額は理由を返す(long yen, string expected)
    {
        Assert.Contains(expected, InitialFunds.Validate(yen));
    }

    [Theory]
    [InlineData("10", 100_000)]
    [InlineData("120", 1_200_000)]
    [InlineData("１２０", 1_200_000)]   // 全角
    [InlineData("1,000", 10_000_000)]
    [InlineData(" 10000 ", 100_000_000)]
    public void 万円単位の入力を円に直す(string text, long expected)
    {
        var (yen, error) = InitialFunds.ParseManYen(text);

        Assert.Null(error);
        Assert.Equal(expected, yen);
    }

    [Theory]
    [InlineData(null, "入力してください")]
    [InlineData("", "入力してください")]
    [InlineData("9", "10万円以上")]
    [InlineData("10001", "1億円以下")]
    [InlineData("99999999999999999999999", "1億円以下")]
    [InlineData("10.5", "数字だけ")]
    [InlineData("-50", "数字だけ")]
    [InlineData("百万", "数字だけ")]
    public void 受け付けられない入力は理由を返す(string? text, string expected)
    {
        Assert.Contains(expected, InitialFunds.ParseManYen(text).Error);
    }

    [Fact]
    public void ボタンの金額はすべて範囲内で初期値を含む()
    {
        Assert.All(InitialFunds.Choices, yen => Assert.Null(InitialFunds.Validate(yen)));
        Assert.Contains(InitialFunds.Default, InitialFunds.Choices);
    }

    [Theory]
    [InlineData(1_000_000, "100万円")]
    [InlineData(10_000_000, "1,000万円")]
    [InlineData(100_000_000, "1億円")]
    [InlineData(1_234_567, "1,234,567円")]
    [InlineData(0, "0円")]
    public void 金額を短い形で表示する(long yen, string expected)
    {
        Assert.Equal(expected, YenFormat.Short(yen));
    }
}
