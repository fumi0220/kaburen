using System.Text.Json;
using System.Text.Json.Serialization;
using Kaburen.Core.Stocks.Replay;
using Microsoft.JSInterop;

namespace Kaburen.Web.Services;

/// <summary>
/// 実際の株価での練習。データは J-Quants API（無料プラン）から、中継サーバーを通して受け取る。
/// 規約により、データは契約した本人だけが使う。AIには送らず、書き出すファイルにも入れない。
/// </summary>
public sealed class ReplayService(AiCoach server, BrowserService browser)
{
    // 「kaburen.」で始まらない名前にして、書き出すファイルの対象から外す
    private const string Key = "kaburen-replay";

    private bool _isLoaded;

    public ReplayGame? Game { get; private set; }

    /// <summary>この端末に保存できなかったか。</summary>
    public bool HasSaveError { get; private set; }

    public async Task LoadAsync()
    {
        await server.LoadAsync();
        if (_isLoaded)
        {
            return;
        }

        _isLoaded = true;
        try
        {
            if (await browser.GetAsync(Key) is { } json
                && JsonSerializer.Deserialize(json, ReplayJsonContext.Default.ReplayGame) is { IsUsable: true } game)
            {
                Game = game;
            }
        }
        catch (Exception ex) when (ex is JsonException or JSException)
        {
            // 読めないデータは使わず、新しく始めてもらう
        }
    }

    /// <summary>株価を受け取って始める。できなければ理由を返す。</summary>
    public async Task<string?> StartAsync(string code, bool isBlind)
    {
        PriceResponse? answer;
        try
        {
            answer = JsonSerializer.Deserialize(await server.SendAsync(HttpMethod.Get, "/api/prices?code=" + Uri.EscapeDataString(code)), PriceJsonContext.Default.PriceResponse);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            answer = null;
        }

        if (answer is not { Ok: true })
        {
            return Reason(answer?.Error);
        }

        answer.Code = code;
        if (ReplayGame.Start(answer, isBlind, Random.Shared.Next) is not { } game)
        {
            return "株価の日数が足りないため、練習に使えません。ほかの会社を選んでください。";
        }

        Game = game;
        await SaveAsync();
        return null;
    }

    public async Task SaveAsync()
    {
        try
        {
            await browser.SetAsync(Key, JsonSerializer.Serialize(Game!, ReplayJsonContext.Default.ReplayGame));
            HasSaveError = false;
        }
        catch (JSException)
        {
            HasSaveError = true;
        }
    }

    /// <summary>保存した株価と練習の記録を、この端末から消す。</summary>
    public async Task DeleteAsync()
    {
        await browser.RemoveAsync(Key);
        Game = null;
    }

    private static string Reason(string? error) => error switch
    {
        "wrong_code" => "合言葉が違います。設定で入れ直してください。",
        "not_configured" => "J-Quantsのキーが、まだ中継サーバーに登録されていません。",
        "bad_api_key" => "J-Quantsに断られました。キーが正しいか、無料プランの期限（1年）が切れていないかを確認してください。",
        "too_many_requests" => "短い間に続けて使ったため、止められました。2分ほど待ってから試してください。",
        "no_data" => "この番号の株価が見つかりません。番号を確かめてください。",
        "bad_request" => "4文字の証券コードを入力してください。",
        _ => "株価を受け取れませんでした。時間をおいて試してください。",
    };
}

internal sealed class PriceResponse : PastPrices
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PriceResponse))]
internal sealed partial class PriceJsonContext : JsonSerializerContext;
