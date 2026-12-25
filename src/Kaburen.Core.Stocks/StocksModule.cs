using Kaburen.Core.Common.Products;

namespace Kaburen.Core.Stocks;

/// <summary>株式版の登録情報とメニュー（設計書 3.3(5)）。</summary>
public sealed class StocksModule : IProductModule
{
    public const string ProductId = "stocks";
    public const string GameKey = "kaburen.stocks.game";

    public string Id => ProductId;
    public string DisplayName => "株式";
    public bool IsAvailable => true;
    public bool RequiresInitialFunds => true;

    public IReadOnlyList<ProductMenuItem> MenuItems { get; } =
    [
        new("market", "マーケット", "stocks/market"),
        new("list", "銘柄", "stocks/list"),
        new("orders", "注文照会", "stocks/orders"),
        new("account", "口座管理", "stocks/account"),
        new("review", "振り返り", "stocks/review"),
        new("learn", "学ぶ", "stocks/learn"),
    ];
}
