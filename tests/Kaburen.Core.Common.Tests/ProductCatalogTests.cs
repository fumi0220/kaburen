using Kaburen.Core.Common.Products;

namespace Kaburen.Core.Common.Tests;

public class ProductCatalogTests
{
    private static readonly ComingSoonProduct Fx = new("fx", "FX");

    [Fact]
    public void 準備中の商品を選んでも練習できる商品になる()
    {
        var catalog = new ProductCatalog([Fx, new Available()]);

        Assert.Equal("available", catalog.Default.Id);
        Assert.Equal("available", catalog.FindAvailableOrDefault("fx").Id);
        Assert.Equal("available", catalog.FindAvailableOrDefault(null).Id);
    }

    [Fact]
    public void 同じIDの登録や練習できる商品がない登録は受け付けない()
    {
        Assert.Throws<ArgumentException>(() => new ProductCatalog([new Available(), new Available()]));
        Assert.Throws<ArgumentException>(() => new ProductCatalog([Fx]));
    }

    private sealed class Available : IProductModule
    {
        public string Id => "available";
        public string DisplayName => "練習用";
        public bool IsAvailable => true;
        public bool RequiresInitialFunds => false;
        public IReadOnlyList<ProductMenuItem> MenuItems => [];
    }
}
