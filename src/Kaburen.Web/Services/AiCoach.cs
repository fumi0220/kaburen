using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.JSInterop;

namespace Kaburen.Web.Services;

/// <summary>
/// AIコーチ。中継サーバー（worker フォルダ）を通して、AIのコメントを受け取る。
/// 使えないときは理由を返し、画面側がルールのコーチに切り替える。
/// </summary>
public sealed class AiCoach(HttpClient http, BrowserService browser, IConfiguration configuration)
{
    // 合言葉をファイルに書き出さないよう、保存データの「kaburen.」とは別の名前にする
    private const string Key = "kaburen-ai";
    private const string CodeHeader = "X-Access-Code";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(55);

    private AiCoachSettings? _settings;

    /// <summary>中継サーバーの場所。まだ用意していないときは空。</summary>
    private readonly string _url = configuration["AiCoachUrl"] ?? "";

    public bool HasServer => _url.Length > 0;
    public bool IsOn => HasServer && _settings is { IsOn: true, Code.Length: > 0 };

    /// <summary>ニュースの文章をAIに書かせるか。</summary>
    public bool IsNewsOn => IsOn && _settings!.IsNewsOn;

    public bool HasCode => _settings is { Code.Length: > 0 };

    public async Task LoadAsync()
    {
        if (_settings is not null || !HasServer)
        {
            return;
        }

        try
        {
            var json = await browser.GetAsync(Key);
            _settings = json is null ? new() : JsonSerializer.Deserialize(json, AiJsonContext.Default.AiCoachSettings) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or JSException)
        {
            _settings = new();
        }
    }

    /// <summary>設定を保存する。code が null なら、合言葉は変えない。保存できたら true。</summary>
    public async Task<bool> SaveAsync(bool isOn, string? code = null, bool? isNewsOn = null)
    {
        _settings = new() { IsOn = isOn, Code = code?.Trim() ?? _settings?.Code ?? "", IsNewsOn = isNewsOn ?? _settings?.IsNewsOn ?? false };
        try
        {
            await browser.SetAsync(Key, JsonSerializer.Serialize(_settings, AiJsonContext.Default.AiCoachSettings));
            return true;
        }
        catch (JSException)
        {
            return false;
        }
    }

    /// <summary>AIに聞く。成功したらコメントと残りの回数、使えなければ理由を返す。</summary>
    public async Task<AiAnswer> AskAsync(string text)
    {
        try
        {
            var body = JsonSerializer.SerializeToUtf8Bytes(new() { Text = text }, AiJsonContext.Default.AiRequest);
            var answer = JsonSerializer.Deserialize(await SendAsync(HttpMethod.Post, "/api/coach", body), AiJsonContext.Default.AiResponse);
            return answer is { Ok: true, Comment.Length: > 0 }
                ? new(answer.Comment, answer.Remaining, null)
                : Failed(answer?.Error);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            return Failed(null);
        }
    }

    /// <summary>合言葉を付けて中継サーバーを呼び出し、返ってきた文字（JSON）を返す。つながらなければ例外になる。</summary>
    public async Task<string> SendAsync(HttpMethod method, string path, byte[]? json = null)
    {
        using var request = new HttpRequestMessage(method, _url.TrimEnd('/') + path);
        if (json is not null)
        {
            request.Content = new ByteArrayContent(json) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } };
        }

        request.Headers.TryAddWithoutValidation(CodeHeader, _settings?.Code);
        using var timeout = new CancellationTokenSource(Timeout);
        using var response = await http.SendAsync(request, timeout.Token);
        return await response.Content.ReadAsStringAsync(timeout.Token);
    }

    private static AiAnswer Failed(string? error) => new(null, 0, error switch
    {
        "wrong_code" => "合言葉が違います。設定で入れ直してください",
        "rate_limited" => "今日使える回数の上限に達しました",
        "quota_exceeded" => "AIの無料枠の上限に達しました。時間をおいて試してください",
        "not_configured" => "中継サーバーの設定が終わっていません",
        _ => "AIにつながりませんでした",
    });
}

/// <summary>AIの答え。Error が null なら成功。</summary>
public sealed record AiAnswer(string? Comment, int Remaining, string? Error);

public sealed class AiCoachSettings
{
    public bool IsOn { get; set; }
    public bool IsNewsOn { get; set; }
    public string Code { get; set; } = "";
}

internal sealed class AiRequest
{
    public string Text { get; set; } = "";
}

internal sealed class AiResponse
{
    public bool Ok { get; set; }
    public string? Comment { get; set; }
    public int Remaining { get; set; }
    public string? Error { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AiCoachSettings))]
[JsonSerializable(typeof(AiRequest))]
[JsonSerializable(typeof(AiResponse))]
internal sealed partial class AiJsonContext : JsonSerializerContext;
