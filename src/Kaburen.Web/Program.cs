using Kaburen.Core.Common.Persistence;
using Kaburen.Core.Common.Products;
using Kaburen.Core.Stocks;
using Kaburen.Web;
using Kaburen.Web.Services;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// 練習できる商品の登録。商品を増やすときは、ここに1行追加する
builder.Services.AddSingleton(new ProductCatalog(
[
    new StocksModule(),
    new ComingSoonProduct("fx", "FX"),
]));

// 画面で使うサービスの登録（ここで登録したものは、各画面の @inject で受け取れる）
builder.Services.AddScoped<BrowserService>();
builder.Services.AddScoped<IKeyValueStore>(services => services.GetRequiredService<BrowserService>());
builder.Services.AddScoped(services => new SaveDataService(
    services.GetRequiredService<IKeyValueStore>(), StocksSaveFormat.Version, StocksSaveFormat.Migrations));
builder.Services.AddScoped<AppState>();
builder.Services.AddScoped(_ => new HttpClient());
builder.Services.AddScoped<AiCoach>();
builder.Services.AddScoped<ReplayService>();
builder.Services.AddScoped<NewsWriter>();

await builder.Build().RunAsync();
