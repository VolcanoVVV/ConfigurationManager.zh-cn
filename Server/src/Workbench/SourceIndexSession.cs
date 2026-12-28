namespace SimpleTranslatorCS;

internal sealed record SourceIndexStatus(string State, bool Ready, int TotalFiles, int ProcessedFiles,
    int CachedFiles, int SkippedFiles, int RetryAfterSeconds);

// All scheduling and publication use the workbench lock. The worker only touches immutable
// inputs and its own progress counter. A replaced session cannot publish into another install.
internal sealed class SourceIndexSession(object sync, string modPath, LocaleDomainIndex domains,
    IReadOnlyCollection<string> excluded, Action<string>? warn, TimeProvider? time = null)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly CancellationTokenSource _stop = new();
    private volatile SourceIndexProgress _progress = new();
    private DateTimeOffset _nextRefresh;
    private bool _failed;
    private bool _building;
    private bool _forceQueued;
    private bool _forced;

    internal WorkbenchSourceIndex Current { get; private set; } = WorkbenchSourceIndex.Empty;
    internal bool Ready { get; private set; }
    internal Task Completion { get; private set; } = Task.CompletedTask;
    internal SourceIndexStatus Status
    {
        get
        {
            var p = _progress;
            var state = _building ? Ready ? "refreshing" : "building" : _failed ? "failed" : "ready";
            return new(state, Ready, p.TotalFiles, p.ProcessedFiles, p.CachedFiles, p.SkippedFiles,
                _building ? 2 : _failed ? 30 : 0);
        }
    }

    internal void Cancel() => _stop.Cancel();

    internal Task Refresh(bool force = false)
    {
        if (WorkbenchSourceIndex.ModsRoot(modPath) == null)
        {
            Ready = true;
            return Completion;
        }
        if (_building)
        {
            if (force && !_forced)
            {
                _forceQueued = true;
                Ready = false;
            }
            return Completion;
        }
        if (!force && _time.GetUtcNow() < _nextRefresh) return Completion;
        if (force) Ready = false;
        _failed = false;
        _building = true;
        _forced = force;
        _progress = new();
        return Completion = Task.Run(Run);
    }

    private void Run()
    {
        while (true)
        {
            WorkbenchSourceIndex? result = null;
            try
            {
                result = WorkbenchSourceIndex.Build(modPath, domains.CandidateKeys, excluded,
                    value => _progress = value, Warn, _stop.Token, rebuild: _forced);
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                Warn($"来源索引构建失败，将在下次检查时重试。{ServerLogText.Failure(ex)}");
            }

            lock (sync)
            {
                if (_stop.IsCancellationRequested) return;
                if (_forceQueued)
                {
                    _forceQueued = false;
                    _forced = true;
                    _progress = new();
                    continue;
                }
                if (result != null)
                {
                    Current = result;
                    Ready = true;
                }
                _failed = result == null;
                _building = false;
                _nextRefresh = _time.GetUtcNow().AddSeconds(30);
                return;
            }
        }
    }

    private void Warn(string message)
    {
        try { warn?.Invoke(message); }
        catch (Exception) { /* A failing logger must not discard the index. */ }
    }
}
