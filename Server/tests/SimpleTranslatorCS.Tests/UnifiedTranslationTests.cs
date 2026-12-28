using Microsoft.VisualStudio.TestTools.UnitTesting;
using TranslationFoundation;
using System.Net;
using System.Text.Json;

namespace SimpleTranslatorCS.Tests;

[TestClass]
public class UnifiedTranslationTests
{
    [TestMethod]
    public async Task DuplicateIdDoesNotDiscardOtherResultsOrRepeatRequest()
    {
        var calls = 0;
        try
        {
            ServerTranslationProviders.SendOverride = async (request, token) =>
            {
                calls++;
                using var sent = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
                Assert.IsFalse(sent.RootElement.TryGetProperty("response_format", out _));
                var system = sent.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
                StringAssert.Contains(system, "Scav");
                Assert.IsFalse(system.Contains("拾荒者"));
                var content = "{\"t0001\":\"甲\",\"t0001\":\"乙\",\"t0002\":\"物品\"}";
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(
                    JsonSerializer.Serialize(new { choices = new[] { new { message = new { content } } } })) };
            };
            var config = new ServerProviderConfig();
            config.Ai.Endpoint = "https://api.anthropic.com/v1/chat/completions";
            config.Glossary = TranslationGlossary.Parse("Scav\t拾荒者");
            var entries = new[] { "Scav", "Item" }.Select(text => new WorkbenchCatalogEntry
                { Id = text, Domain = "item", Origin = "mod", SourceGroup = "mod",
                    SourceGroupName = "Fixture", English = text, Chinese = "" }).ToArray();
            var result = await ServerTranslationProviders.TranslateAsync("ai", entries, config, new ServerProviderSecrets(), CancellationToken.None);
            Assert.AreEqual(1, calls);
            Assert.AreEqual(1, result.Count);
            Assert.AreEqual("物品", result["Item"]);
        }
        finally { ServerTranslationProviders.SendOverride = null; }
    }

    [TestMethod]
    public void GameTextUsesSharedProtection()
    {
        foreach (var pair in new[] { ("Delay -10 ms", "延迟 10 毫秒"), ("Wait 250 ms", "等待 250 秒"),
            ("Press K", "按下 J"), ("Set {Name}", "设置 {name}"), ("Use config/foo.ini", "使用 config/bar.ini") })
            Assert.ThrowsException<InvalidOperationException>(() => ServerTranslationValidation.Validate(pair.Item1, pair.Item2));
        Assert.AreEqual("等待 250 毫秒\r\n", ServerTranslationValidation.Validate("Wait 250 ms\r\n", "等待 250 毫秒"));
        Assert.AreEqual("PMC已就绪", ServerTranslationValidation.Validate("PMC ready", "PMC已就绪"));
        Assert.ThrowsException<InvalidOperationException>(() => ServerTranslationValidation.Validate("Loot Scav", "搜刮拾荒者"));
        Assert.IsFalse(TranslationRequestPolicy.Parameters("https://api.anthropic.com/v1/chat/completions",
            "claude-haiku-4-5", "auto", "off", 4096, true).ContainsKey("response_format"));
    }
}
