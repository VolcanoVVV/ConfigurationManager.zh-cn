using System;
using System.Threading;
using ConfigurationManagerZhCn;
using Newtonsoft.Json.Linq;

internal static partial class Program
{
    private static void CheckOfflineLabels()
    {
        try
        {
            OfflineLabels.Configure(OfflineMode.Dictionary);
            Check(OfflineLabels.Resolve("1. General Settings", true) == "1. 通用设置" &&
                  OfflineLabels.Resolve("MaxDistance", true) == "最大距离" &&
                  OfflineLabels.Resolve("Show Teammates", true) == "显示队友", "built-in offline labels preserve section ordering");
            Check(OfflineLabels.Resolve("Show Unknowns", true) == null &&
                  OfflineLabels.Resolve("混合 Settings", true) == null, "unrecognized phrases remain intact");
            Check(OfflineLabels.Validate("Text", "<b>文本</b>") == null &&
                  OfflineLabels.Validate("Text", "Text") == null, "reject invalid local model output");
            using var server = new MockServer();
            server.Reply = request => (200, "{\"translatedText\":\"战局提示\"}");
            OfflineLabels.Configure(OfflineMode.LocalModel, new Uri(server.Url).Port);
            OfflineLabels.Resolve("Do not queue previews", false);
            OfflineLabels.Resolve("Header {0}", true);
            OfflineLabels.Resolve("https://example.invalid", true);
            OfflineLabels.Resolve("General", true);
            for (var n = 0; n < 8; n++) OfflineLabels.Resolve("Raid Tips", true);
            Check(SpinWait.SpinUntil(() => OfflineLabels.Resolve("Raid Tips", false) == "战局提示", 5000),
                "local model updates session display asynchronously");
            var sent = JObject.Parse(server.Requests[0].Body);
            Check(server.Requests.Count == 1 && sent.Count == 4 && (string)sent["q"] == "Raid Tips" &&
                sent["api_key"] == null, "only unique unhandled plain labels reach loopback without credentials");
            server.Reply = request => (500, "unavailable");
            OfflineLabels.Resolve("Quest Tips", true);
            Check(SpinWait.SpinUntil(() => OfflineLabels.Unavailable, 5000) &&
                OfflineLabels.Resolve("General", true) == "通用", "model error falls back to dictionary");
            OfflineLabels.Configure(OfflineMode.Off);
            Check(OfflineLabels.Resolve("General", true) == null && OfflineLabels.Resolve("Raid Tips", false) == null,
                "turning off clears the session overlay");
        }
        finally { OfflineLabels.Configure(OfflineMode.Off); }
    }
}
