using System.Text.Json.Serialization;

namespace Kaburen.Web.Services;

/// <summary>利用者が選んだ設定。ゲームをやり直しても残す。</summary>
public sealed class AppSettings
{
    public const string Key = "kaburen.settings";

    /// <summary>選べるテーマ（保存する値と、画面に出す名前）。</summary>
    public static IReadOnlyList<(string Value, string Label)> Themes { get; } =
        [("dark", "ダーク"), ("light", "ライト"), ("system", "端末に合わせる")];

    /// <summary>選択中の商品のID。</summary>
    public string? ProductId { get; set; }

    public string Theme { get; set; } = "dark";
}

/// <summary>JSON に変換するための情報（ビルドのときに自動で作られる）。</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class WebJsonContext : JsonSerializerContext;
