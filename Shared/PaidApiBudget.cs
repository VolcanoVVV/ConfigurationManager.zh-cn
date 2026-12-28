using System;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace TranslationFoundation
{
    internal sealed class PaidApiBudget
    {
        internal const int DefaultTokens = 120000;
        internal const int DefaultRequests = 100;
        private readonly object _sync = new object();
        private readonly HashSet<string> _attempts = new HashSet<string>(StringComparer.Ordinal);
        private long _inFlight;
        private int _requests;
        private long _tokens;
        private int _failures;
        internal int Requests => _requests;
        internal long Tokens => _tokens;
        internal Action Changed = delegate { };

        internal PaidApiBudget(int requests = 0, long tokens = 0)
        {
            _requests = Math.Max(0, requests);
            _tokens = Math.Max(0, tokens);
        }

        internal long Reserve(int maxRequests, int maxTokens, int maxOutputTokens, string payload)
        {
            lock (_sync) return ReserveLocked(maxRequests, maxTokens, maxOutputTokens, payload);
        }

        private long ReserveLocked(int maxRequests, int maxTokens, int maxOutputTokens, string payload)
        {
            if (_failures != 0 || _inFlight != 0)
                throw new PaidApiLimitException("前一请求失败或尚未结束，已停止发送。");
            if (_requests >= (maxRequests > 0 ? Math.Min(maxRequests, 10000) : DefaultRequests))
                throw new PaidApiLimitException("已达到任务请求次数上限，已保存结果保留。");
            var reserved = (long)Encoding.UTF8.GetByteCount(payload) + 256 + Math.Max(256, Math.Min(32768, maxOutputTokens));
            var limit = maxTokens > 0 ? maxTokens : DefaultTokens;
            if (_tokens >= limit || reserved > limit - _tokens)
                throw new PaidApiLimitException("剩余 token 预算不足以发送本批请求，请缩小批次或调整任务额度。");
            using (var sha = SHA256.Create())
                if (!_attempts.Add(Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(payload)))))
                    throw new PaidApiLimitException("本任务已发送过相同请求，已阻止重复扣费。");
            _inFlight = reserved;
            _requests++;
            _tokens += reserved;
            Changed();
            return reserved;
        }

        internal void Complete(long reserved, long? input, long? output, bool success)
        {
            lock (_sync)
            {
                if (_inFlight == 0 || reserved != _inFlight)
                    throw new PaidApiLimitException("请求额度记录不匹配，已停止发送。");
                _inFlight = 0;
                // Missing, zero or invalid usage must never return credit. Failed requests may still be billed.
                if (input > 0 && output > 0)
                {
                    var actual = Math.Min(int.MaxValue, input.Value) + Math.Min(int.MaxValue, output.Value);
                    _tokens += (success ? actual : Math.Max(actual, reserved)) - reserved;
                }
                if (!success) _failures++;
                Changed();
            }
        }
    }
    internal sealed class PaidApiLimitException : InvalidOperationException
    { internal PaidApiLimitException(string message) : base(message) { } }
}
