using Kaburen.Web.Services;
using Microsoft.AspNetCore.Components;

namespace Kaburen.Web.Components;

/// <summary>ゲームの状態を表示する画面の共通部分。状態が変わったら、表示を更新する。</summary>
public abstract class GamePage : ComponentBase, IDisposable
{
    [Inject] protected AppState State { get; set; } = null!;

    protected override void OnInitialized() => State.Changed += OnChanged;

    private void OnChanged() => InvokeAsync(StateHasChanged);

    public void Dispose()
    {
        State.Changed -= OnChanged;
        GC.SuppressFinalize(this);
    }
}
