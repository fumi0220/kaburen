using Kaburen.Core.Common.Calendar;

namespace Kaburen.Core.Common.Tests;

public class BusinessCalendarTests
{
    // 2027年1月4日は月曜日
    private static readonly DateOnly Monday = new(2027, 1, 4);

    [Fact]
    public void 平日は営業日で土日は休み()
    {
        var week = Enumerable.Range(0, 7).Select(i => BusinessCalendar.IsBusinessDay(Monday.AddDays(i)));

        Assert.Equal([true, true, true, true, true, false, false], week);
    }

    [Fact]
    public void 月曜日の次は火曜日()
    {
        Assert.Equal(new DateOnly(2027, 1, 5), BusinessCalendar.Next(Monday));
    }

    [Theory]
    [InlineData(8)]   // 金曜日
    [InlineData(9)]   // 土曜日
    [InlineData(10)]  // 日曜日
    public void 週末をまたぐと次の月曜日になる(int day)
    {
        Assert.Equal(new DateOnly(2027, 1, 11), BusinessCalendar.Next(new DateOnly(2027, 1, day)));
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(4, 8)]
    [InlineData(5, 11)]
    [InlineData(15, 25)]
    public void 指定した営業日数だけ進む(int count, int expectedDay)
    {
        Assert.Equal(new DateOnly(2027, 1, expectedDay), BusinessCalendar.AddBusinessDays(Monday, count));
    }

    [Fact]
    public void マイナスの日数は受け付けない()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BusinessCalendar.AddBusinessDays(Monday, -1));
    }
}
