using System.Text.Json;
using Kaburen.Core.Stocks.Replay;

namespace Kaburen.Core.Stocks.Tests;

public class ReplayPicksTests
{
    private static readonly DateOnly Today = new(2027, 1, 4);

    private static ListedIssue Issue(string code, string scale, string sector = "自動車・輸送機") =>
        new() { Code = code, CoName = "会社" + code, S17Nm = sector, ScaleCat = scale };

    [Fact]
    public void 大型株の普通株だけを4文字の番号で取り出す()
    {
        var picks = ReplayPicks.From(
        [
            Issue("72030", "TOPIX Core30"), Issue("67580", "TOPIX Large70"), Issue("12340", "TOPIX Mid400"),
            Issue("99990", "-"), Issue("25935", "TOPIX Large70"), Issue("72030", "TOPIX Core30"),
        ], Today);

        Assert.Equal(new[] { "6758", "7203" }, picks.Items.Select(p => p.Code));
        Assert.Equal(Today, picks.SavedOn);
    }

    [Fact]
    public void 一覧が少なければ_決めておいた会社から選ぶ()
    {
        var picks = ReplayPicks.From([Issue("72030", "TOPIX Core30")], Today);
        Assert.False(picks.IsUsable);
        Assert.Contains(picks.Pick(n => n - 1), ReplayPicks.Fallback);
    }

    [Fact]
    public void 業種を先に選ぶので_会社の少ない業種も選ばれる()
    {
        var issues = Enumerable.Range(1, 30).Select(i => Issue($"{1000 + i}0", "TOPIX Large70", "電機・精密"))
            .Append(Issue("94320", "TOPIX Core30", "情報通信・サービスその他"))
            .ToList();
        var picks = ReplayPicks.From(issues, Today);

        // 業種は2つ（名前の順で、情報通信が先）。会社の数に関係なく、どちらの業種も同じ確率で選ばれる
        Assert.Equal("9432", picks.Pick(_ => 0));
    }

    [Fact]
    public void 三十日たつと取り直す()
    {
        var picks = new ReplayPicks { SavedOn = Today };
        Assert.False(picks.IsOld(Today.AddDays(29)));
        Assert.True(picks.IsOld(Today.AddDays(30)));
        Assert.True(picks.IsOld(Today.AddDays(-1)));
    }

    [Fact]
    public void J_Quantsの答えの形を読める()
    {
        var page = JsonSerializer.Deserialize(
            """{"data":[{"Date":"2027-01-04","Code":"72030","CoName":"テスト","S17Nm":"自動車・輸送機","ScaleCat":"TOPIX Core30","Mkt":"0111"}],"pagination_key":"abc"}""",
            ListedIssueJsonContext.Default.ListedIssuePage)!;

        Assert.Equal("72030", page.Data![0].Code);
        Assert.Equal("TOPIX Core30", page.Data[0].ScaleCat);
        Assert.Equal("abc", page.PaginationKey);
    }
}
