using Application.Interface;
using Microsoft.Extensions.Caching.Memory;

namespace Infrastructure.Services
{
    /// <summary>
    /// In-process implementation. With several API instances each one counts on its own,
    /// so swap in a distributed store if strict account lockout is required.
    /// </summary>
    public class MemoryLoginAttemptTracker : ILoginAttemptTracker
    {
        public const int MaxFailures = 5;
        public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(10);

        private readonly IMemoryCache _cache;

        private readonly bool _recordMetrics;

        /// <param name="recordMetrics">False when this tracker only backs up a Redis one, which counts the lockouts itself.</param>
        public MemoryLoginAttemptTracker(IMemoryCache cache, bool recordMetrics = true)
        {
            _cache = cache;
            _recordMetrics = recordMetrics;
        }

        public bool IsLockedOut(string key) => IsLockedOut(key, MaxFailures);

        public bool IsLockedOut(string key, int maxFailures)
        {
            return _cache.TryGetValue(CacheKey(key), out int failures) && failures >= maxFailures;
        }

        public void RegisterFailure(string key)
        {
            var cacheKey = CacheKey(key);
            _cache.TryGetValue(cacheKey, out int failures);

            // Every failure extends the window, so the lock lasts LockoutDuration after the last attempt.
            _cache.Set(cacheKey, failures + 1, LockoutDuration);

            // Counted when the account becomes locked, not for every attempt that follows
            if (_recordMetrics && failures + 1 == MaxFailures)
                Application.Common.PlatformMetrics.AccountLockouts.Add(1);
        }

        public void Reset(string key)
        {
            _cache.Remove(CacheKey(key));
        }

        private static string CacheKey(string key) => $"LoginFailures:{key.Trim().ToLowerInvariant()}";
    }
}
