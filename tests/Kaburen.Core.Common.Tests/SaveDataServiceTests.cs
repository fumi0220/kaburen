using System.Text.Json.Serialization;
using Kaburen.Core.Common.Persistence;

namespace Kaburen.Core.Common.Tests;

public class SaveDataServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.FromHours(9));

    [Fact]
    public async Task 初めて使うときは版番号を書く()
    {
        var store = new MemoryStore();

        Assert.Equal(SaveDataStatus.Ready, await new SaveDataService(store, 1, []).PrepareAsync());
        Assert.Equal("1", store.Data["kaburen.version"]);
    }

    [Fact]
    public async Task 新しい版のデータは変更せずに知らせる()
    {
        var store = new MemoryStore();
        store.Data["kaburen.version"] = "99";

        Assert.Equal(SaveDataStatus.TooNew, await new SaveDataService(store, 1, []).PrepareAsync());
        Assert.Equal("99", store.Data["kaburen.version"]);
    }

    [Fact]
    public async Task 古い版のデータを順番に移行する()
    {
        var store = new MemoryStore();
        store.Data["kaburen.version"] = "1";
        store.Data["kaburen.old"] = "値";
        var service = new SaveDataService(store, 3, [new AddMark(2), new Rename(1)]);

        Assert.Equal(SaveDataStatus.Ready, await service.PrepareAsync());

        Assert.Equal("3", store.Data["kaburen.version"]);
        Assert.Equal("値!", store.Data["kaburen.new"]);
        Assert.False(store.Data.ContainsKey("kaburen.old"));
    }

    [Fact]
    public async Task 保存したデータを同じ内容で読める()
    {
        var service = new SaveDataService(new MemoryStore(), 1, []);

        await service.SaveAsync("kaburen.sample", new Sample { Name = "テスト", Count = 3 }, TestJsonContext.Default.Sample);
        var loaded = await service.LoadAsync("kaburen.sample", TestJsonContext.Default.Sample);

        Assert.Equal("テスト", loaded!.Name);
        Assert.Equal(3, loaded.Count);
    }

    [Fact]
    public async Task 壊れたデータはデータなしとして扱い元の文字を残す()
    {
        var store = new MemoryStore();
        store.Data["kaburen.sample"] = "{こわれた";

        Assert.Null(await new SaveDataService(store, 1, []).LoadAsync("kaburen.sample", TestJsonContext.Default.Sample));
        Assert.Equal("{こわれた", store.Data["kaburen.sample.broken"]);
    }

    [Fact]
    public async Task 書き出したファイルを別の端末で読み込める()
    {
        var from = new MemoryStore();
        from.Data["kaburen.version"] = "1";
        from.Data["kaburen.sample"] = "{\"name\":\"移す\"}";
        from.Data["ほかのサイト"] = "対象外";
        var text = await new SaveDataService(from, 1, []).ExportAsync(Now);

        var to = new MemoryStore();
        to.Data["kaburen.gone"] = "消えるデータ";
        to.Data["ほかのサイト"] = "残るデータ";
        var service = new SaveDataService(to, 1, []);
        var (file, error) = service.ParseExport(text);

        Assert.Null(error);
        Assert.Equal(Now, file!.ExportedAt);
        Assert.False(file.Data.ContainsKey("ほかのサイト"));

        await service.ApplyImportAsync(file);

        Assert.Equal("{\"name\":\"移す\"}", to.Data["kaburen.sample"]);
        Assert.Equal("1", to.Data["kaburen.version"]);
        Assert.False(to.Data.ContainsKey("kaburen.gone"));
        Assert.Equal("残るデータ", to.Data["ほかのサイト"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ただの文字")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"app\":\"other\",\"version\":1,\"data\":{}}")]
    [InlineData("{\"app\":\"kaburen\",\"version\":1,\"data\":{\"other.key\":\"x\"}}")]
    [InlineData("{\"app\":\"kaburen\",\"version\":1,\"data\":null}")]
    public void 関係のないファイルは読み込まない(string text)
    {
        var (file, error) = new SaveDataService(new MemoryStore(), 1, []).ParseExport(text);

        Assert.Null(file);
        Assert.Contains("読み込めません", error);
    }

    [Fact]
    public void 新しい版で書き出したファイルは読み込まない()
    {
        var (_, error) = new SaveDataService(new MemoryStore(), 1, [])
            .ParseExport("{\"app\":\"kaburen\",\"version\":2,\"data\":{}}");

        Assert.Contains("新しい版", error);
    }

    [Fact]
    public async Task 読み込みの途中で失敗したら元のデータに戻す()
    {
        var store = new MemoryStore { FailOnceOnKey = "kaburen.b" };
        store.Data["kaburen.version"] = "1";
        store.Data["kaburen.keep"] = "元のデータ";
        var file = new ExportFile { Data = new() { ["kaburen.a"] = "1", ["kaburen.b"] = "2" } };

        await Assert.ThrowsAsync<IOException>(() => new SaveDataService(store, 1, []).ApplyImportAsync(file));

        Assert.Equal("元のデータ", store.Data["kaburen.keep"]);
        Assert.False(store.Data.ContainsKey("kaburen.a"));
    }

    private sealed class Rename(int from) : ISaveMigration
    {
        public int FromVersion => from;

        public void Apply(IDictionary<string, string> data)
        {
            data["kaburen.new"] = data["kaburen.old"];
            data.Remove("kaburen.old");
        }
    }

    private sealed class AddMark(int from) : ISaveMigration
    {
        public int FromVersion => from;
        public void Apply(IDictionary<string, string> data) => data["kaburen.new"] += "!";
    }
}

public sealed class Sample
{
    public string Name { get; set; } = "";
    public int Count { get; set; }
}

[JsonSerializable(typeof(Sample))]
internal sealed partial class TestJsonContext : JsonSerializerContext;
