namespace Kaburen.Core.Common.Products;

/// <summary>まだ練習できない「準備中」の商品。メニューに名前だけを表示するために使う。</summary>
public sealed class ComingSoonProduct(string id, string displayName) : IProductModule
{
    public string Id { get; } = id;
    public string DisplayName { get; } = displayName;
    public bool IsAvailable => false;
    public bool RequiresInitialFunds => false;
    public IReadOnlyList<ProductMenuItem> MenuItems => [];
}
