using System.Text.Json;
using Hoova.Core;

namespace HoovaCore.Tests;

/// <summary>The language rule against the bench cases shared with the Mac (bench/): the Mac gets them all.</summary>
[TestClass]
public sealed class LanguageTests
{
    private static string Bench(string file)
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            var path = Path.Combine(folder.FullName, "bench", file);
            if (File.Exists(path)) return path;
        }
        throw new FileNotFoundException(file);
    }

    [TestMethod]
    [DataRow("cas.json")]
    [DataRow("cas-wikipedia.json")]
    [DataRow("cas-contexte.json")]
    public void EveryBenchPassageIsRecognized(string file)
    {
        var recognizer = new SimpleLanguageRecognizer();
        using var cases = JsonDocument.Parse(File.ReadAllText(Bench(file)));
        var missed = cases.RootElement.EnumerateArray()
            .Where(c => recognizer.Recognize(c.GetProperty("context").GetString()!)?[..2] != c.GetProperty("textLanguage").GetString()![..2])
            .Select(c => c.GetProperty("id").GetString())
            .ToList();
        Assert.IsEmpty(missed, string.Join(", ", missed));
    }

    [TestMethod]
    public void TheAnswerIsInTheContextsLanguage()
    {
        var language = new ExplanationLanguage(new SimpleLanguageRecognizer(), systemLanguage: () => "none");
        using var cases = JsonDocument.Parse(File.ReadAllText(Bench("cas-langue-contexte.json")));
        foreach (var c in cases.RootElement.EnumerateArray())
        {
            string? Get(string name) => c.TryGetProperty(name, out var value) ? value.GetString() : null;
            var capture = new Capture(Get("term")!, Get("context")!) { Title = Get("title"), Before = Get("before"), After = Get("after") };
            Assert.AreEqual(Get("textLanguage"), language.Code(capture)[..2], Get("id"));
        }
    }

    [TestMethod]
    public void ChineseScriptsAreTold()
    {
        var recognizer = new SimpleLanguageRecognizer();
        Assert.AreEqual("zh-Hans", recognizer.Recognize("我们把用户信息存放在数据库里，每天晚上自动备份。"));
        Assert.AreEqual("zh-Hant", recognizer.Recognize("我們把使用者資訊存放在資料庫裡，每天晚上自動備份。"));
        Assert.AreEqual("ja", recognizer.Recognize("このAPIを使えば、天気のデータを簡単に取得できます。"));
        Assert.AreEqual("ko", recognizer.Recognize("프로젝트 마감일은 다음 주 금요일입니다."));
        Assert.IsNull(recognizer.Recognize("Deadline : vendredi"));
    }
}
