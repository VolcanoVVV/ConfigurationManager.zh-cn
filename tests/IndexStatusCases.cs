using System;
using ConfigurationManagerZhCn;
using Newtonsoft.Json.Linq;

internal static class IndexStatusCases
{
    internal static void Run()
    {
        void Verify(bool condition)
        {
            if (!condition) throw new Exception("Unexpected source index state or UI message");
        }
        var now = DateTime.UtcNow;
        var watch = new SourceIndexWatch();
        var status = new JObject { ["state"] = "building", ["ready"] = false, ["totalFiles"] = 0 };
        var response = new JObject { ["sourceIndex"] = status, ["retryAfterSeconds"] = 3 };
        Verify(SourceIndexStatus.Read(response, false) == null && SourceIndexStatus.Read(new JObject(), true) == null);
        watch.Observe(SourceIndexStatus.Read(response, true), now);
        Verify(watch.Blocked && watch.Waiting && !watch.Due(now.AddSeconds(2)) && watch.Due(now.AddSeconds(3)));
        Verify(watch.Status.Progress == null && watch.Message.Contains("正在建立") && !watch.Message.Contains("/0"));
        status["processedFiles"] = status["totalFiles"] = 120;
        status["cachedFiles"] = 28;
        watch.Observe(SourceIndexStatus.Read(response, true), now.AddSeconds(5));
        Verify(watch.Blocked && watch.Status.Progress == 1f && watch.Message.Contains("120/120") && watch.Message.Contains("缓存 28"));
        Verify(watch.Expired(now.AddMinutes(3)) && !watch.Waiting && watch.Message.Contains("手动刷新"));
        status["state"] = "refreshing";
        status["ready"] = true;
        watch.Observe(SourceIndexStatus.Read(response, true), now);
        Verify(!watch.Blocked && watch.Waiting && watch.Message.Contains("检查模组"));
        status["state"] = "failed";
        status["retryAfterSeconds"] = 30;
        watch.Observe(SourceIndexStatus.Read(response, true), now);
        Verify(!watch.Blocked && !watch.Waiting && watch.Message.Contains("上次目录"));
        status["ready"] = false;
        watch.Observe(SourceIndexStatus.Read(response, true), now);
        Verify(watch.Blocked && !watch.Waiting && watch.Message.Contains("30 秒"));
        status["state"] = "ready";
        status["ready"] = true;
        status["skippedFiles"] = 1;
        watch.Observe(SourceIndexStatus.Read(response, true), now);
        Verify(!watch.Blocked && !watch.Waiting && watch.Message.Contains("跳过 1"));
        Console.WriteLine("PASS: source index progress, timeout, old service, refresh and fallback messages.");
    }
}
