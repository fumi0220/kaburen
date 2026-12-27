using System.Text.Json;
using System.Text.Json.Serialization;
using Kaburen.Core.Stocks.Market;

namespace Kaburen.Web.Services;

/// <summary>日付を進めるたびに、今夜の架空ニュースをAIに書き直してもらう。使えなければ元の文章のままにする。</summary>
public sealed class NewsWriter(AppState state, AiCoach ai)
{
    private bool _isStarted;
    private int _latest;

    /// <summary>画面に出す状況。何もなければ null。</summary>
    public string? Status { get; private set; }

    public event Action? Changed;

    /// <summary>起動時に1回呼ぶ。</summary>
    public async Task StartAsync()
    {
        if (!_isStarted)
        {
            _isStarted = true;
            await ai.LoadAsync();
            state.DayAdvanced += () => _ = WriteAsync();
        }
    }

    private async Task WriteAsync()
    {
        var turn = ++_latest;
        if (!ai.IsNewsOn || state.Stocks is not { } game || NewsRewrite.Targets(game.Market) is not { Count: > 0 } targets)
        {
            Show(null);
            return;
        }

        Show("AIが今夜のニュースを書いています…");
        NewsResponse? answer = null;
        try
        {
            var body = JsonSerializer.SerializeToUtf8Bytes(new NewsRequest { Text = NewsRewrite.Describe(targets) }, NewsJsonContext.Default.NewsRequest);
            answer = JsonSerializer.Deserialize(await ai.SendAsync(HttpMethod.Post, "/api/news", body), NewsJsonContext.Default.NewsResponse);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            // 下で「使えなかった」と表示する
        }

        if (answer is { Ok: true, Items: { } items })
        {
            await state.ApplyNewsAsync(game, items);
        }

        // 待っている間に次の日へ進んでいたら、新しい方の表示を残す
        if (turn == _latest)
        {
            Show(answer is { Ok: true } ? null : answer?.Error == "rate_limited"
                ? "今日のAIのニュースは上限に達したため、いつもの文章です。"
                : "AIを使えなかったため、いつもの文章です。");
        }
    }

    private void Show(string? status)
    {
        Status = status;
        Changed?.Invoke();
    }
}

internal sealed class NewsRequest
{
    public string Text { get; set; } = "";
}

internal sealed class NewsResponse
{
    public bool Ok { get; set; }
    public List<NewsDraft>? Items { get; set; }
    public string? Error { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(NewsRequest))]
[JsonSerializable(typeof(NewsResponse))]
internal sealed partial class NewsJsonContext : JsonSerializerContext;
