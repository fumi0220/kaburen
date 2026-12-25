namespace Kaburen.Core.Common.Products;

/// <summary>登録された商品の一覧。メニューバーはこの一覧から自動で作る。</summary>
public sealed class ProductCatalog
{
    public ProductCatalog(IEnumerable<IProductModule> products)
    {
        Products = products.ToList();

        if (Products.Select(p => p.Id).Distinct().Count() != Products.Count)
        {
            throw new ArgumentException("同じIDの商品が登録されています。", nameof(products));
        }

        Default = Products.FirstOrDefault(p => p.IsAvailable)
            ?? throw new ArgumentException("練習できる商品が1つも登録されていません。", nameof(products));
    }

    public IReadOnlyList<IProductModule> Products { get; }

    /// <summary>最初に選ばれる商品（練習できる商品のうち、先頭のもの）。</summary>
    public IProductModule Default { get; }

    /// <summary>IDから商品を選ぶ。見つからないときや準備中のときは、最初の商品を返す。</summary>
    public IProductModule FindAvailableOrDefault(string? id) =>
        Products.FirstOrDefault(p => p.Id == id && p.IsAvailable) ?? Default;
}
