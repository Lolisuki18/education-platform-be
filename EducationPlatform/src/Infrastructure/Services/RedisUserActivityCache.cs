using Application.Interface;
using Microsoft.Extensions.Caching.Memory;
using StackExchange.Redis;

namespace Infrastructure.Services
{
    /// <summary>
    /// Every authenticated request reads this, so the entries stay in memory (no network round trip). What Redis adds
    /// is the invalidation: when one instance changes an account, it tells the others to drop their copy at once,
    /// instead of letting them serve the old status until <see cref="MemoryUserActivityCache.CacheDuration"/> ends.
    /// </summary>
    public class RedisUserActivityCache : IUserActivityCache
    {
        public const string Channel = "ep:user-status-invalidated";

        private readonly MemoryUserActivityCache _local;
        private readonly ISubscriber _subscriber;

        // Distinguishes our own messages from the other instances', so we do not remove an entry twice
        private readonly string _instanceId = Guid.NewGuid().ToString("N");

        public RedisUserActivityCache(IMemoryCache memory, IConnectionMultiplexer redis)
        {
            _local = new MemoryUserActivityCache(memory);
            _subscriber = redis.GetSubscriber();

            try
            {
                _subscriber.Subscribe(RedisChannel.Literal(Channel), (_, message) =>
                {
                    var parts = message.ToString().Split('|', 2);
                    if (parts.Length == 2 && parts[0] != _instanceId && Guid.TryParse(parts[1], out var userId))
                        _local.Invalidate(userId);
                });
            }
            catch (Exception ex) when (ex is RedisException or TimeoutException)
            {
                // Without the subscription this instance still works: an entry just lives until it expires
                Application.Common.PlatformMetrics.RedisFallbacks.Add(1, new KeyValuePair<string, object?>("component", "status_cache"));
            }
        }

        public bool TryGet(Guid userId, out UserStatus status) => _local.TryGet(userId, out status);

        public void Set(Guid userId, UserStatus status) => _local.Set(userId, status);

        public void Invalidate(Guid userId)
        {
            _local.Invalidate(userId);

            // Fire and forget: a lost message only means the other instances keep the entry until it expires
            try
            {
                _subscriber.Publish(RedisChannel.Literal(Channel), $"{_instanceId}|{userId}", CommandFlags.FireAndForget);
            }
            catch (Exception ex) when (ex is RedisException or TimeoutException)
            {
                Application.Common.PlatformMetrics.RedisFallbacks.Add(1, new KeyValuePair<string, object?>("component", "status_cache"));
            }
        }
    }
}
