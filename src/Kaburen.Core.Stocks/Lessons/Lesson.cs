using System.Text.Json.Serialization;

namespace Kaburen.Core.Stocks.Lessons;

/// <summary>レッスン1回分。</summary>
/// <param name="Id">保存データとURLに使う名前。後から変えないこと。</param>
/// <param name="TryPath">学んだことを試す画面のURLと、その案内。</param>
public sealed record Lesson(
    string Id, string Title, IReadOnlyList<LessonSection> Sections, IReadOnlyList<Question> Questions, string TryPath, string TryText);

/// <summary>見出しと文章。ShowCandle が true なら、ローソク足の図を付ける。</summary>
public sealed record LessonSection(string Heading, string[] Paragraphs, bool ShowCandle = false);

/// <summary>確認問題。Answer は正解の番号（0から）。</summary>
public sealed record Question(string Text, string[] Options, int Answer, string Explanation);

/// <summary>レッスンの進み具合。ゲームをやり直しても残すため、ゲームとは別に保存する。</summary>
public sealed class LessonProgress
{
    public const string Key = "kaburen.stocks.lessons";

    public List<string> Completed { get; set; } = [];
}

/// <summary>JSON に変換するための情報（ビルドのときに自動で作られる）。</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(LessonProgress))]
public sealed partial class LessonJsonContext : JsonSerializerContext;
