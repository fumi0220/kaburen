using Kaburen.Core.Stocks.Data;

namespace Kaburen.Core.Stocks.Tests;

public class LessonsTests
{
    [Fact]
    public void レッスンは9回で名前が重ならず確認問題の正解は選択肢の中にある()
    {
        Assert.Equal(9, LessonTexts.All.Count);
        Assert.Equal(9, LessonTexts.All.Select(l => l.Id).Distinct().Count());
        Assert.All(LessonTexts.All, l =>
        {
            Assert.True(l.Sections.Count >= 3 && l.Questions.Count >= 3);
            Assert.All(l.Questions, q =>
            {
                Assert.InRange(q.Answer, 0, q.Options.Length - 1);
                Assert.Equal(q.Options.Length, q.Options.Distinct().Count());
            });
        });
    }

    [Fact]
    public void 用語は50語以上で名前が重ならない()
    {
        Assert.True(Glossary.All.Count >= 50);
        Assert.Equal(Glossary.All.Count, Glossary.All.Select(t => t.Name).Distinct().Count());
    }

    [Theory]
    [InlineData("PER", "PER")]
    [InlineData("ｐｅｒ", "PER")]      // 全角の小文字
    [InlineData("さしね", "逆指値")]    // 読みがな
    [InlineData("配当 権利", "権利付き最終日")]
    public void 用語を名前や読みや説明から探せる(string query, string expected)
    {
        Assert.Contains(expected, Glossary.Search(query).Select(t => t.Name));
    }

    [Fact]
    public void 見つからないときは空で何も入力しないとすべて出る()
    {
        Assert.Empty(Glossary.Search("存在しない言葉"));
        Assert.Equal(Glossary.All.Count, Glossary.Search(" ").Count());
    }
}
