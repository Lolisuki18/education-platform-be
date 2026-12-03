using System.Threading.RateLimiting;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Infrastructure.Services
{
    /// <summary>
    /// A fixed-window rate limiter whose counter lives in Redis, so the limit holds for the whole fleet and not per
    /// instance. When Redis cannot be reached the request is not refused for that reason: the limiter falls back to a
    /// local window (per instance, which is what it was before Redis) and counts the fallback in a metric.
    /// </summary>
    public sealed class RedisFixedWindowRateLimiter : RateLimiter
    {
        // INCR and the expiry must be one step, or a crash in between would leave a counter that never resets
        private const string Script = @"
            local count = redis.call('INCR', KEYS[1])
            if count == 1 then redis.call('PEXPIRE', KEYS[1], ARGV[1]) end
            return {count, redis.call('PTTL', KEYS[1])}";

        private readonly IConnectionMultiplexer _redis;
        private readonly string _key;
        private readonly int _permitLimit;
        private readonly TimeSpan _window;
        private readonly RateLimiter _fallback;
        private readonly ILogger? _logger;
        private long _lastWarning;

        public RedisFixedWindowRateLimiter(
            IConnectionMultiplexer redis,
            string key,
            int permitLimit,
            TimeSpan window,
            ILogger? logger = null)
        {
            _redis = redis;
            _key = key;
            _permitLimit = permitLimit;
            _window = window;
            _logger = logger;
            _fallback = new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
                QueueLimit = 0,
                AutoReplenishment = true
            });
        }

        public override TimeSpan? IdleDuration => _fallback.IdleDuration;

        public override RateLimiterStatistics? GetStatistics() => _fallback.GetStatistics();

        protected override RateLimitLease AttemptAcquireCore(int permitCount)
        {
            try
            {
                var result = (RedisResult[])_redis.GetDatabase()
                    .ScriptEvaluate(Script, new RedisKey[] { _key }, new RedisValue[] { (long)_window.TotalMilliseconds })!;
                return ToLease(result);
            }
            catch (Exception ex) when (ex is RedisException or TimeoutException)
            {
                return FallBack(ex).AttemptAcquire(permitCount);
            }
        }

        protected override async ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken)
        {
            try
            {
                var result = (RedisResult[])(await _redis.GetDatabase()
                    .ScriptEvaluateAsync(Script, new RedisKey[] { _key }, new RedisValue[] { (long)_window.TotalMilliseconds }))!;
                return ToLease(result);
            }
            catch (Exception ex) when (ex is RedisException or TimeoutException)
            {
                return await FallBack(ex).AcquireAsync(permitCount, cancellationToken);
            }
        }

        private RateLimitLease ToLease(RedisResult[] result)
        {
            var count = (long)result[0];
            var ttlMilliseconds = Math.Max(0, (long)result[1]);

            return count <= _permitLimit
                ? new Lease(true, null)
                : new Lease(false, TimeSpan.FromMilliseconds(ttlMilliseconds));
        }

        private RateLimiter FallBack(Exception ex)
        {
            Application.Common.PlatformMetrics.RedisFallbacks.Add(1, new KeyValuePair<string, object?>("component", "rate_limit"));

            // One line a minute is enough to notice, and spares the log when Redis is down under load
            var now = Environment.TickCount64;
            if (_logger != null && now - Interlocked.Read(ref _lastWarning) > 60_000)
            {
                Interlocked.Exchange(ref _lastWarning, now);
                _logger.LogWarning(ex, "Redis is unavailable for rate limiting; using a per-instance limit instead.");
            }

            return _fallback;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _fallback.Dispose();

            base.Dispose(disposing);
        }

        private sealed class Lease : RateLimitLease
        {
            private readonly TimeSpan? _retryAfter;

            public Lease(bool isAcquired, TimeSpan? retryAfter)
            {
                IsAcquired = isAcquired;
                _retryAfter = retryAfter;
            }

            public override bool IsAcquired { get; }

            public override IEnumerable<string> MetadataNames => _retryAfter.HasValue
                ? new[] { MetadataName.RetryAfter.Name }
                : Array.Empty<string>();

            public override bool TryGetMetadata(string metadataName, out object? metadata)
            {
                if (_retryAfter.HasValue && metadataName == MetadataName.RetryAfter.Name)
                {
                    metadata = _retryAfter.Value;
                    return true;
                }

                metadata = null;
                return false;
            }
        }
    }
}
