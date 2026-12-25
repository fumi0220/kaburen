using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kaburen.Core.Common.Persistence;

/// <summary>書き出したファイルの中身。</summary>
public sealed class ExportFile
{
    public const string AppName = "kaburen";

    public string App { get; set; } = "";
    public int Version { get; set; }
    public DateTimeOffset ExportedAt { get; set; }
    public Dictionary<string, string> Data { get; set; } = [];
}

/// <summary>
/// JSON に変換するための情報を、ビルドのときに自動で作る（ソース生成）。
/// 公開用のビルドでは使われていないコードが削られるため、実行時に調べる方式より安全。
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(ExportFile))]
internal sealed partial class ExportJsonContext : JsonSerializerContext;
