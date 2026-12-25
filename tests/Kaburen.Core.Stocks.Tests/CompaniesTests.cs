using Kaburen.Core.Common.Calendar;
using Kaburen.Core.Stocks.Data;
using Kaburen.Core.Stocks.Market;

namespace Kaburen.Core.Stocks.Tests;

public class CompaniesTests
{
    private static IEnumerable<DateOnly> YearOf2027()
    {
        for (var d = new DateOnly(2027, 1, 1); d.Year == 2027; d = BusinessCalendar.Next(d))
        {
            yield return d;
        }
    }

    [Fact]
    public void 会社は20社以上で番号も名前も重ならない()
    {
        Assert.True(Companies.All.Count >= 20);
        Assert.Equal(Companies.All.Count, Companies.All.Select(c => c.Code).Distinct().Count());
        Assert.Equal(Companies.All.Count, Companies.All.Select(c => c.Name).Distinct().Count());
    }

    [Fact]
    public void 十万円で百株買える会社が複数ある()
    {
        Assert.True(Companies.All.Count(c => c.Price * 100 <= 100_000) >= 5);
    }

    [Fact]
    public void すべての会社に業種とニュースの文章があり株価は刻みに合う()
    {
        Assert.All(Companies.All, c =>
        {
            Assert.NotNull(Companies.SectorOf(c));
            Assert.True(NewsTexts.Good[c.SectorId].Length >= 2);
            Assert.True(NewsTexts.Bad[c.SectorId].Length >= 2);
            Assert.True(PriceRules.IsOnTick(c.Price));
            Assert.Equal(0, c.Dividend % 2);
        });
    }

    [Fact]
    public void 決算は年4回で配当は年2回()
    {
        Assert.All(Companies.All, c =>
        {
            Assert.Equal(4, YearOf2027().Count(c.IsEarningsDay));
            Assert.Equal(c.Dividend > 0 ? 2 : 0, YearOf2027().Count(c.IsExDividendDate));
        });
    }

    [Fact]
    public void 配当の日程は権利付き最終日_配当落ち日_権利確定日の順に並ぶ()
    {
        // 3月決算。2027年3月31日は水曜日
        var company = Companies.Get("1101");

        Assert.True(company.IsLastCumDividendDate(new DateOnly(2027, 3, 29)));
        Assert.True(company.IsExDividendDate(new DateOnly(2027, 3, 30)));
        Assert.True(company.IsRecordDate(new DateOnly(2027, 3, 31)));
    }
}
