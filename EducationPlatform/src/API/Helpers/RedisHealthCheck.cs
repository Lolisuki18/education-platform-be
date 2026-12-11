using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace API.Helpers
{
    /// <summary>
    /// Pings Redis. A Redis outage only costs shared state (login lockouts, distributed rate limits), the API still
    /// answers, so it reports Degraded (readiness stays 200) rather than taking the instance out of rotation.
    /// </summary>
    public class RedisHealthCheck : IHealthCheck
    {
        private readonly IConnectionMultiplexer _redis;

        public RedisHealthCheck(IConnectionMultiplexer redis)
        {
            _redis = redis;
        }

        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            try
            {
                var latency = await _redis.GetDatabase().PingAsync();
                return HealthCheckResult.Healthy($"Redis answered in {latency.TotalMilliseconds:0} ms");
            }
            catch (Exception ex)
            {
                return HealthCheckResult.Degraded("Redis is not reachable", ex);
            }
        }
    }
}
