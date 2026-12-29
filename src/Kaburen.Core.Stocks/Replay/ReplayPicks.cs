using System.Text.Json.Serialization;

namespace Kaburen.Core.Stocks.Replay;

/// <summary>J-Quants API の上場銘柄一覧の1件（使う項目だけ）。</summary>
public sealed class ListedIssue
{
    public string Code { get; set; } = "";
    public string CoName { get; set; } = "";
    public string S17Nm { get; set; } = "";
    public string ScaleCat { get; set; } = "";
}

/// <summary>上場銘柄一覧の1回分の答え。続きがあれば PaginationKey が入る。</summary>
public sealed class ListedIssuePage
{
    // 外側の項目名だけ小文字（中の各項目は大文字で始まる）
    [JsonPropertyName("data")]
    public List<ListedIssue>? Data { get; set; }

    [JsonPropertyName("pagination_key")]
    public string? PaginationKey { get; set; }
}

/// <summary>おまかせで選ぶ会社の候補。</summary>
public sealed record ReplayPick(string Code, string Name, string Sector);

/// <summary>
/// 「おまかせで始める」で使う会社の一覧。J-Quants API の上場銘柄一覧から、TOPIX の大型株（Core30 と Large70）を選ぶ。
/// 規約により、一覧は契約した本人の端末にだけ保存する（ソースコードには書かない）。
/// </summary>
public sealed class ReplayPicks
{
    /// <summary>一覧を取り直すまでの日数。</summary>
    public const int KeepDays = 30;

    /// <summary>一覧が取れないときに使う会社。業種が偏らないように選んだ、よく知られた会社。</summary>
    public static IReadOnlyList<string> Fallback { get; } =
        ["7203", "6758", "9432", "8306", "9984", "7974", "4502", "8058", "6501", "9020", "2914", "4063", "6902", "7267", "8766", "9433", "4901", "6367", "8031", "2802"];

    private static readonly HashSet<string> Scales = ["TOPIX Core30", "TOPIX Large70"];

    public DateOnly SavedOn { get; set; }
    public List<ReplayPick> Items { get; set; } = [];

    [JsonIgnore] public bool IsUsable => Items.Count >= Fallback.Count;

    public bool IsOld(DateOnly today) => today.DayNumber - SavedOn.DayNumber >= KeepDays || today < SavedOn;

    /// <summary>上場銘柄一覧から、大型株だけを取り出す。</summary>
    public static ReplayPicks From(IEnumerable<ListedIssue> issues, DateOnly today) => new()
    {
        SavedOn = today,
        Items = issues.Where(i => Scales.Contains(i.ScaleCat) && ShortCode(i.Code) is not null)
            .Select(i => new ReplayPick(ShortCode(i.Code)!, i.CoName, i.S17Nm))
            .DistinctBy(p => p.Code)
            .OrderBy(p => p.Code, StringComparer.Ordinal)
            .ToList(),
    };

    /// <summary>J-Quants の5桁の銘柄コード（例：72030）を、4文字（例：7203）にする。普通株以外は null。</summary>
    public static string? ShortCode(string code) =>
        code.Length == 5 && code[4] == '0' ? code[..4] : null;

    /// <summary>業種を先に選んでから、その業種の会社を選ぶ（会社の多い業種ばかりにならないように）。</summary>
    /// <param name="pick">0以上、指定した数未満の乱数を返す。</param>
    public string Pick(Func<int, int> pick)
    {
        if (!IsUsable)
        {
            return Fallback[pick(Fallback.Count)];
        }

        var sectors = Items.GroupBy(p => p.Sector).OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
        var sector = sectors[pick(sectors.Count)].ToList();
        return sector[pick(sector.Count)].Code;
    }
}

/// <summary>J-Quants API の答えを読むための情報（項目名は J-Quants のまま）。</summary>
[JsonSerializable(typeof(ListedIssuePage))]
public sealed partial class ListedIssueJsonContext : JsonSerializerContext;

/// <summary>おまかせの一覧を、端末に保存するための情報。</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ReplayPicks))]
public sealed partial class ReplayPicksJsonContext : JsonSerializerContext;
