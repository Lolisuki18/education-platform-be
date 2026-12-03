using Application.Interface;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Infrastructure.Services
{
    /// <summary>
    /// Failed-attempt counters kept in Redis, so every API instance sees the same count and a lock holds
    /// whichever instance receives the next request. Behaves like <see cref="MemoryLoginAttemptTracker"/>:
    /// each failure restarts the window, so the lock lasts <see cref="MemoryLoginAttemptTracker.LockoutDuration"/>
    /// after the last attempt. When Redis fails, a sign-in must not fail with it: the instance counts on its own
    /// until Redis is back (per-instance lockout is what it had before Redis).
    /// </summary>
    public class RedisLoginAttemptTracker : ILoginAttemptTracker
    {
        private readonly IConnectionMultiplexer _redis;
        private readonly ILoginAttemptTracker _fallback;
        private readonly ILogger<RedisLoginAttemptTracker>? _logger;
        private long _lastWarning;

        public RedisLoginAttemptTracker(
            IConnectionMultiplexer redis,
            MemoryLoginAttemptTracker fallback,
            ILogger<RedisLoginAttemptTracker>? logger = null)
        {
            _redis = redis;
            _fallback = fallback;
            _logger = logger;
        }

        public bool IsLockedOut(string key) => IsLockedOut(key, MemoryLoginAttemptTracker.MaxFailures);

        public bool IsLockedOut(string key, int maxFailures)
        {
            try
            {
                var value = _redis.GetDatabase().StringGet(CacheKey(key));
                return value.HasValue && (long)value >= maxFailures;
            }
            catch (Exception ex) when (ex is RedisException or TimeoutException)
            {
                Failed(ex);
                return _fallback.IsLockedOut(key, maxFailures);
            }
        }

        public void RegisterFailure(string key)
        {
            // Keep the local count too: if Redis is down on the next request, the failures so far are not forgotten
            _fallback.RegisterFailure(key);

            try
            {
                var db = _redis.GetDatabase();
                var cacheKey = CacheKey(key);

                var failures = db.StringIncrement(cacheKey);
                db.KeyExpire(cacheKey, MemoryLoginAttemptTracker.LockoutDuration);

                if (failures == MemoryLoginAttemptTracker.MaxFailures)
                    Application.Common.PlatformMetrics.AccountLockouts.Add(1);
            }
            catch (Exception ex) when (ex is RedisException or TimeoutException)
            {
                Failed(ex);
            }
        }

        public void Reset(string key)
        {
            _fallback.Reset(key);

            try
            {
                _redis.GetDatabase().KeyDelete(CacheKey(key));
            }
            catch (Exception ex) when (ex is RedisException or TimeoutException)
            {
                Failed(ex);
            }
        }

        private void Failed(Exception ex)
        {
            Application.Common.PlatformMetrics.RedisFallbacks.Add(1, new KeyValuePair<string, object?>("component", "login_lockout"));

            var now = Environment.TickCount64;
            if (_logger != null && now - Interlocked.Read(ref _lastWarning) > 60_000)
            {
                Interlocked.Exchange(ref _lastWarning, now);
                _logger.LogWarning(ex, "Redis is unavailable for login lockouts; counting failures in this instance only.");
            }
        }

        private static string CacheKey(string key) => $"ep:login-failures:{key.Trim().ToLowerInvariant()}";
    }
}
