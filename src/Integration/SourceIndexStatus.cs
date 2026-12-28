using System;
using Newtonsoft.Json.Linq;

namespace ConfigurationManagerZhCn
{
    // Shared by the game and the standalone workbench. Only expose protocol fields to the browser.
    internal sealed class SourceIndexStatus
    {
        internal const string Feature = "source-index-status";
        internal readonly string State;
        internal readonly bool Ready;
        internal readonly int TotalFiles, ProcessedFiles, CachedFiles, SkippedFiles, RetryAfterSeconds;
        internal float? Progress => Scanning && TotalFiles > 0 ? (float?)Math.Min(1f, (float)ProcessedFiles / TotalFiles) : null;
        internal bool Scanning => State == "building" || State == "refreshing";

        private SourceIndexStatus(JObject status, JObject response)
        {
            State = (string)status["state"];
            Ready = (bool)status["ready"];
            TotalFiles = Count(status["totalFiles"]);
            ProcessedFiles = Count(status["processedFiles"]);
            CachedFiles = Count(status["cachedFiles"]);
            SkippedFiles = Count(status["skippedFiles"]);
            var retry = Count(status["retryAfterSeconds"] ?? response["retryAfterSeconds"]);
            RetryAfterSeconds = retry > 0 ? Math.Min(retry, 120) : State == "failed" ? 30 : Scanning ? 2 : 0;
            Message = Describe();
        }

        private static int Count(JToken value) => value?.Type == JTokenType.Integer &&
            int.TryParse(value.ToString(), out var count) ? Math.Max(0, count) : 0;

        internal static SourceIndexStatus Read(JObject response, bool supported)
        {
            if (!supported || !(response?["sourceIndex"] is JObject status) ||
                status["ready"]?.Type != JTokenType.Boolean || status["state"]?.Type != JTokenType.String) return null;
            return new SourceIndexStatus(status, response);
        }

        internal string Message { get; }
        private string Describe()
        {
            var counts = TotalFiles > 0 ? "（" + ProcessedFiles + "/" + TotalFiles + "，缓存 " + CachedFiles + "）" : "";
            var skipped = SkippedFiles > 0 ? " 跳过 " + SkippedFiles + " 个文件，请检查服务端日志。" : "";
            if (State == "failed") return "来源索引构建失败，" + (Ready ? "仍可使用上次目录。" : "暂时无法读取目录。") +
                "请检查服务端日志，约 " + RetryAfterSeconds + " 秒后手动刷新。" + skipped;
            if (!Ready) return "正在建立来源索引" + counts + "。草稿已保留，暂缓翻译和提交。" + skipped;
            if (Scanning) return "正在检查模组变化" + counts + "。可继续使用上次目录。" + skipped;
            return skipped.Trim();
        }

        internal JObject ToJson() => new JObject
        {
            ["state"] = State, ["ready"] = Ready, ["totalFiles"] = TotalFiles,
            ["processedFiles"] = ProcessedFiles, ["cachedFiles"] = CachedFiles,
            ["skippedFiles"] = SkippedFiles, ["retryAfterSeconds"] = RetryAfterSeconds,
            ["message"] = Message
        };
    }

    // Callers drive this from visible UI ticks. No timer survives a closed panel.
    internal sealed class SourceIndexWatch
    {
        internal SourceIndexStatus Status { get; private set; }
        private DateTime _deadline, _next;
        internal bool Stopped { get; private set; }
        internal bool Waiting => Status?.Scanning == true && !Stopped;
        internal bool Due(DateTime now) => Waiting && now >= _next;
        internal bool Blocked => Status?.Ready == false;
        internal string Message => (Status?.Message ?? "") + (Stopped ? " 自动检查已停止，请手动刷新目录。" : "");

        internal void Observe(SourceIndexStatus status, DateTime now)
        {
            if (!Waiting || status?.Scanning != true) _deadline = now.AddMinutes(3);
            Status = status;
            Stopped = false;
            _next = now.AddSeconds(status?.RetryAfterSeconds ?? 0);
        }

        internal bool Expired(DateTime now)
        {
            if (Waiting && now >= _deadline) Stopped = true;
            return Stopped;
        }

        internal void Stop() { Stopped = true; }
    }
}
