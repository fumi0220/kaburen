using System.Text.Json;
using Kaburen.Core.Common.Products;

namespace Kaburen.Core.Stocks.Tests;

public class StocksGameTests
{
    [Fact]
    public void 始めたときの現金は初期資金と同じ()
    {
        var game = StocksGame.Start(300_000, seed: 1);

        Assert.Equal(300_000, game.InitialFunds);
        Assert.Equal(300_000, game.Cash);
        Assert.Equal(new DateOnly(2027, 1, 4), game.Today);
        Assert.True(game.IsValid());
    }

    [Theory]
    [InlineData(90_000)]
    [InlineData(100_010_000)]
    public void 範囲外の資金では始められない(long yen)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => StocksGame.Start(yen, seed: 1));
    }

    [Fact]
    public void 五日進むと週末を飛ばして次の月曜日になる()
    {
        var game = StocksGame.Start(1_000_000, seed: 1);
        for (var i = 0; i < 5; i++)
        {
            game.AdvanceDay();
        }

        Assert.Equal(new DateOnly(2027, 1, 11), game.Today);
    }

    [Fact]
    public void 保存して読み直しても同じ内容になる()
    {
        // 乱数の状態は桁が大きいので、最大値でも変わらないことを確かめる
        var game = StocksGame.Start(1_000_000, seed: 1);
        game.AdvanceDay();
        game.RandomState = ulong.MaxValue;

        var json = JsonSerializer.Serialize(game, StocksJsonContext.Default.StocksGame);
        var loaded = JsonSerializer.Deserialize(json, StocksJsonContext.Default.StocksGame)!;

        Assert.Equal(ulong.MaxValue, loaded.RandomState);
        Assert.Equal(game.Today, loaded.Today);
        Assert.Equal(game.Cash, loaded.Cash);
        Assert.True(loaded.IsValid());
    }

    [Fact]
    public void おかしな保存データを見分ける()
    {
        Assert.False(new StocksGame().IsValid());

        var game = StocksGame.Start(1_000_000, seed: 1);
        game.Cash = -1;
        Assert.False(game.IsValid());
    }

    [Fact]
    public void 版1の保存データは資金と日付を引き継いで市場が加わる()
    {
        var data = new Dictionary<string, string>
        {
            [StocksModule.GameKey] = """{"initialFunds":300000,"cash":300000,"today":"2027-01-11","randomState":123}""",
        };

        Migrate(data);
        var game = JsonSerializer.Deserialize(data[StocksModule.GameKey], StocksJsonContext.Default.StocksGame)!;

        Assert.True(game.IsValid());
        Assert.Equal(300_000, game.InitialFunds);
        Assert.Equal(new DateOnly(2027, 1, 11), game.Today);
    }

    [Fact]
    public void 版1の壊れたデータは変更しない()
    {
        var data = new Dictionary<string, string> { [StocksModule.GameKey] = "{x" };
        Migrate(data);
        Assert.Equal("{x", data[StocksModule.GameKey]);
    }

    private static void Migrate(IDictionary<string, string> data)
    {
        foreach (var migration in StocksSaveFormat.Migrations.OrderBy(m => m.FromVersion))
        {
            migration.Apply(data);
        }
    }

    [Fact]
    public void メニューは設計書の順番で並びキーは商品ごとに分かれる()
    {
        IProductModule module = new StocksModule();

        Assert.Equal(["マーケット", "銘柄", "注文照会", "口座管理", "振り返り", "学ぶ"], module.MenuItems.Select(m => m.Label));
        Assert.Equal("kaburen.stocks.", module.StorageKeyPrefix);
        Assert.StartsWith(module.StorageKeyPrefix, StocksModule.GameKey);
    }
}
