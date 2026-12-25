using Kaburen.Core.Common.Persistence;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Kaburen.Web.Services;

/// <summary>ブラウザの機能（保存・テーマ・ファイル）を使う。実際の処理は wwwroot/js/kaburen.js にある。</summary>
public sealed class BrowserService(IJSRuntime js) : IKeyValueStore, IAsyncDisposable
{
    private IJSObjectReference? _module;

    public async Task<string?> GetAsync(string key) =>
        await (await ModuleAsync()).InvokeAsync<string?>("getItem", key);

    public async Task SetAsync(string key, string value) =>
        await (await ModuleAsync()).InvokeVoidAsync("setItem", key, value);

    public async Task RemoveAsync(string key) =>
        await (await ModuleAsync()).InvokeVoidAsync("removeItem", key);

    public async Task<IReadOnlyList<string>> GetKeysAsync() =>
        await (await ModuleAsync()).InvokeAsync<string[]>("getKeys");

    public async Task ApplyThemeAsync(string theme) =>
        await (await ModuleAsync()).InvokeVoidAsync("applyTheme", theme);

    public async Task ScrollToTopAsync() =>
        await (await ModuleAsync()).InvokeVoidAsync("scrollToTop");

    /// <summary>触れた場所が、部品の左端から何割の位置かを返す。</summary>
    public async Task<double> RelativeXAsync(ElementReference element, double clientX) =>
        await (await ModuleAsync()).InvokeAsync<double>("relativeX", element, clientX);

    /// <summary>文字をファイルとして書き出す。戻り値は shared / cancelled / downloaded のどれか。</summary>
    public async Task<string> SaveFileAsync(string name, string text) =>
        await (await ModuleAsync()).InvokeAsync<string>("saveFile", name, text);

    /// <summary>文字をコピーする。ブラウザに断られたら false。</summary>
    public async Task<bool> CopyTextAsync(string text) =>
        await (await ModuleAsync()).InvokeAsync<bool>("copyText", text);

    public async ValueTask DisposeAsync()
    {
        if (_module is not null)
        {
            await _module.DisposeAsync();
        }
    }

    // 最初に使うときに1回だけ、JavaScript のファイルを読み込む
    private async Task<IJSObjectReference> ModuleAsync() =>
        _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./js/kaburen.js");
}
