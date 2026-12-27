using System.Text.Json;
using Kaburen.Core.Common.Persistence;
using Kaburen.Core.Common.Products;
using Kaburen.Core.Stocks;
using Kaburen.Core.Stocks.Lessons;
using Kaburen.Core.Stocks.Market;
using Kaburen.Core.Stocks.Missions;
using Kaburen.Core.Stocks.Trading;
using Microsoft.JSInterop;

namespace Kaburen.Web.Services;

/// <summary>アプリ全体で共有する状態。画面はここから値を読み、変更もここを通して行う。</summary>
public sealed class AppState(ProductCatalog catalog, SaveDataService saveData, BrowserService browser)
{
    /// <summary>状態が変わったことを画面に知らせる。受け取った画面は表示を更新する。</summary>
    public event Action? Changed;

    /// <summary>日付を進めて、保存まで終わったときに知らせる。</summary>
    public event Action? DayAdvanced;

    public bool IsLoaded { get; private set; }

    /// <summary>このアプリより新しい版の保存データがあり、使えない状態か。</summary>
    public bool IsSaveTooNew { get; private set; }

    /// <summary>保存や読み込みに失敗したときの説明。問題がなければ null。</summary>
    public string? StorageError { get; private set; }

    public ProductCatalog Catalog => catalog;
    public IProductModule Product { get; private set; } = catalog.Default;
    public AppSettings Settings { get; private set; } = new();

    /// <summary>株式版のゲーム。まだ始めていないときは null。</summary>
    public StocksGame? Stocks { get; private set; }

    /// <summary>レッスンの進み具合。ゲームをやり直しても残る。</summary>
    public LessonProgress Lessons { get; private set; } = new();

    /// <summary>今達成したばかりのミッション。</summary>
    public IReadOnlyList<Mission> NewMissions { get; private set; } = [];

    /// <summary>選択中の商品で、初期資金の設定がまだ済んでいないか。</summary>
    public bool NeedsInitialFunds => Product.RequiresInitialFunds && Stocks is null;

    /// <summary>起動時と、保存データを読み込んだ後に呼ぶ。</summary>
    public async Task LoadAsync()
    {
        try
        {
            IsSaveTooNew = await saveData.PrepareAsync() == SaveDataStatus.TooNew;
            if (!IsSaveTooNew)
            {
                Settings = await saveData.LoadAsync(AppSettings.Key, WebJsonContext.Default.AppSettings) ?? new();
                if (AppSettings.Themes.All(t => t.Value != Settings.Theme))
                {
                    Settings.Theme = "dark";
                }

                Product = catalog.FindAvailableOrDefault(Settings.ProductId);

                Lessons = await saveData.LoadAsync(LessonProgress.Key, LessonJsonContext.Default.LessonProgress) ?? new();

                var game = await saveData.LoadAsync(StocksModule.GameKey, StocksJsonContext.Default.StocksGame);
                Stocks = game?.IsValid() == true ? game : null;
                if (Stocks is not null && MarketEngine.AddMissingCompanies(Stocks.Market))
                {
                    // アプリの更新で増えた会社を、練習中の市場にも加える
                    await SaveStocksAsync();
                }

                await browser.ApplyThemeAsync(Settings.Theme);
            }
        }
        catch (JSException)
        {
            StorageError = "保存データを読み込めませんでした。ブラウザの設定で、サイトのデータの保存が止められていないか確認してください。";
        }

        IsLoaded = true;
        Changed?.Invoke();
    }

    public async Task SelectProductAsync(IProductModule product)
    {
        if (!product.IsAvailable)
        {
            return;
        }

        Product = product;
        Settings.ProductId = product.Id;
        await SaveSettingsAsync();
    }

    public async Task SetThemeAsync(string theme)
    {
        Settings.Theme = theme;
        await browser.ApplyThemeAsync(theme);
        await SaveSettingsAsync();
    }

    public async Task StartStocksAsync(long initialFunds)
    {
        var seed = unchecked((ulong)System.Random.Shared.NextInt64(long.MinValue, long.MaxValue));
        Stocks = StocksGame.Start(initialFunds, seed);
        await SaveStocksAsync();
    }

    public Task AdvanceDayAsync() => AdvanceDaysAsync(1);

    /// <summary>最大 days 日進める。取引の結果や、確かめたいニュースが出た日で止まる。</summary>
    public async Task AdvanceDaysAsync(int days)
    {
        if (Stocks is null)
        {
            return;
        }

        for (var i = 0; i < days; i++)
        {
            Stocks.AdvanceDay();
            if (Stocks.HasNewsToCheck())
            {
                break;
            }
        }

        await SaveStocksAsync();
        DayAdvanced?.Invoke();
    }

    /// <summary>AIが書き直したニュースを反映する。待っている間にゲームをやり直していたら、何もしない。</summary>
    public async Task ApplyNewsAsync(StocksGame game, IEnumerable<NewsDraft> drafts)
    {
        if (ReferenceEquals(game, Stocks) && drafts.Count(d => NewsRewrite.Apply(game.Market, d)) > 0)
        {
            await SaveStocksAsync();
        }
    }

    /// <summary>お気に入りに入れる、または外す。</summary>
    public async Task ToggleFavoriteAsync(string code)
    {
        if (Stocks is { } game)
        {
            if (!game.Favorites.Remove(code))
            {
                game.Favorites.Add(code);
            }

            await SaveStocksAsync();
        }
    }

    /// <summary>注文を出す。受け付けられないときは理由を返す。</summary>
    public async Task<string?> PlaceOrderAsync(Order order)
    {
        if (Stocks is not { } game)
        {
            return "ゲームを始めてから注文してください。";
        }

        if (TradingDesk.Validate(game, order) is { } error)
        {
            return error;
        }

        TradingDesk.Place(game, order);
        await SaveStocksAsync();
        return null;
    }

    public async Task<string?> AmendOrderAsync(int orderId, int price, int shares, DateOnly validUntil)
    {
        var error = Stocks is { } game ? TradingDesk.Amend(game, orderId, price, shares, validUntil) : "";
        if (error is null)
        {
            Mark(MissionList.AmendedOrder);
            await SaveStocksAsync();
        }

        return error;
    }

    public async Task CancelOrderAsync(int orderId)
    {
        if (Stocks is { } game && TradingDesk.Cancel(game, orderId))
        {
            await SaveStocksAsync();
        }
    }

    /// <summary>レッスンの確認問題にすべて正解したことを記録する。</summary>
    public async Task CompleteLessonAsync(string id)
    {
        if (Lessons.Completed.Contains(id))
        {
            return;
        }

        Lessons.Completed.Add(id);
        await TryStorageAsync(() => saveData.SaveAsync(LessonProgress.Key, Lessons, LessonJsonContext.Default.LessonProgress));
        Changed?.Invoke();
    }

    /// <summary>会社の画面を開いたことを記録する。</summary>
    public async Task MarkCompanyOpenedAsync()
    {
        if (Mark(MissionList.OpenedCompany))
        {
            await SaveStocksAsync();
        }
    }

    /// <summary>売った取引に、振り返りを書く。</summary>
    public async Task WriteReviewAsync(Trade trade, string text)
    {
        trade.Review = text.Trim();
        await SaveStocksAsync();
    }

    /// <summary>「ミッション達成」の表示を閉じる。</summary>
    public void CloseMissionNotice()
    {
        NewMissions = [];
        Changed?.Invoke();
    }

    private bool Mark(string mark)
    {
        if (Stocks is not { } game || game.Marks.Contains(mark))
        {
            return false;
        }

        game.Marks.Add(mark);
        return true;
    }

    /// <summary>今夜のニュースを読んで、明日の動きを予想する。答え合わせを見た後は変えられない。</summary>
    public async Task PredictAsync(NewsItem news, int direction)
    {
        if (Stocks is { } game && news.Date == game.Today && news.Prediction is null)
        {
            news.Prediction = direction;
            await SaveStocksAsync();
        }
    }

    /// <summary>株式版を最初からやり直す。設定とレッスンの進み具合は残す。</summary>
    public async Task ResetStocksAsync()
    {
        if (await TryStorageAsync(() => saveData.RemoveAsync(StocksModule.GameKey)))
        {
            Stocks = null;
            NewMissions = [];
        }

        Changed?.Invoke();
    }

    public Task<string> ExportAsync() => saveData.ExportAsync(DateTimeOffset.Now);

    /// <summary>読み込むファイルの中身を確認する。この時点では何も変更しない。</summary>
    public (ExportFile? File, string? Error) ParseImport(string text)
    {
        var (file, error) = saveData.ParseExport(text);
        if (file is null)
        {
            return (null, error);
        }

        try
        {
            var isValid =
                (!file.Data.TryGetValue(StocksModule.GameKey, out var game)
                    || JsonSerializer.Deserialize(game, StocksJsonContext.Default.StocksGame)?.IsValid() == true)
                && (!file.Data.TryGetValue(AppSettings.Key, out var settings)
                    || JsonSerializer.Deserialize(settings, WebJsonContext.Default.AppSettings) is not null)
                && (!file.Data.TryGetValue(LessonProgress.Key, out var lessons)
                    || JsonSerializer.Deserialize(lessons, LessonJsonContext.Default.LessonProgress)?.Completed is not null);
            return isValid ? (file, null) : Broken();
        }
        catch (JsonException)
        {
            return Broken();
        }

        static (ExportFile?, string?) Broken() => (null, "ファイルの中身が壊れているため、読み込めません。");
    }

    /// <summary>確認済みのファイルで、今の保存データを置き換える。成功したら true。</summary>
    public async Task<bool> ApplyImportAsync(ExportFile file)
    {
        var succeeded = await TryStorageAsync(() => saveData.ApplyImportAsync(file));
        if (succeeded)
        {
            await LoadAsync();
        }

        Changed?.Invoke();
        return succeeded;
    }

    private async Task SaveSettingsAsync()
    {
        await TryStorageAsync(() => saveData.SaveAsync(AppSettings.Key, Settings, WebJsonContext.Default.AppSettings));
        Changed?.Invoke();
    }

    private async Task SaveStocksAsync()
    {
        if (Stocks is { } game)
        {
            // どの操作の後にも通る場所なので、ここでミッションの達成を確かめる
            if (MissionList.Update(game) is { Count: > 0 } achieved)
            {
                NewMissions = achieved;
            }

            await TryStorageAsync(() => saveData.SaveAsync(StocksModule.GameKey, game, StocksJsonContext.Default.StocksGame));
        }

        Changed?.Invoke();
    }

    private async Task<bool> TryStorageAsync(Func<Task> action)
    {
        try
        {
            await action();
            StorageError = null;
            return true;
        }
        catch (JSException)
        {
            StorageError = "保存できませんでした。画面を閉じると、ここまでの変更が失われることがあります。端末の空き容量と、ブラウザの設定を確認してください。";
            return false;
        }
    }
}
