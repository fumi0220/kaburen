namespace Kaburen.Core.Common.Products;

/// <summary>
/// 練習できる商品（株式、FXなど）を表す。
/// 商品を増やすときは、このインターフェースを実装したクラスを作って登録する。
/// </summary>
public interface IProductModule
{
    /// <summary>商品を区別するための短い名前（例：stocks）。保存データのキーやURLに使う。</summary>
    string Id { get; }

    /// <summary>画面に表示する名前（例：株式）。</summary>
    string DisplayName { get; }

    /// <summary>練習できる状態か。false のときは「準備中」と表示し、選べないようにする。</summary>
    bool IsAvailable { get; }

    /// <summary>始めるときに初期資金の設定が必要か。</summary>
    bool RequiresInitialFunds { get; }

    /// <summary>この商品のメニュー（表示する順）。</summary>
    IReadOnlyList<ProductMenuItem> MenuItems { get; }

    /// <summary>保存データのキーの接頭辞（例：kaburen.stocks.）。</summary>
    string StorageKeyPrefix => $"kaburen.{Id}.";
}

/// <summary>商品ごとのメニューの1項目。</summary>
/// <param name="Id">項目を区別するための名前。アイコンの選択にも使う。</param>
/// <param name="Label">画面に表示する名前。</param>
/// <param name="Path">画面のURL（先頭に / を付けない）。</param>
public sealed record ProductMenuItem(string Id, string Label, string Path);
