using System.Threading.RateLimiting;
using Application.Interface;
using FluentAssertions;
using Infrastructure.Services;
using Microsoft.Extensions.Caching.Memory;
using StackExchange.Redis;
using Testcontainers.Redis;
using Xunit;

namespace IntegrationTests
{
    /// <summary>
    /// The rate limit must hold for the whole fleet (two "instances" share one budget), and a Redis outage must
    /// degrade to per-instance behaviour, not to errors.
    /// </summary>
    public class RedisRateLimitingTests : IAsyncLifetime
    {
        private readonly RedisContainer _container = new RedisBuilder("redis:7-alpine").Build();
        private IConnectionMultiplexer _first = null!;
        private IConnectionMultiplexer _second = null!;

        public async Task InitializeAsync()
        {
            await _container.StartAsync();
            _first = await ConnectionMultiplexer.ConnectAsync(_container.GetConnectionString());
            _second = await ConnectionMultiplexer.ConnectAsync(_container.GetConnectionString());
        }

        public async Task DisposeAsync()
        {
            _first.Dispose();
            _second.Dispose();
            await _container.DisposeAsync();
        }

        /// <summary>A connection to nothing: every command fails fast, as when Redis is down.</summary>
        private static IConnectionMultiplexer DeadRedis()
        {
            var options = ConfigurationOptions.Parse("127.0.0.1:1");
            options.AbortOnConnectFail = false;
            options.ConnectTimeout = 200;
            options.SyncTimeout = 200;
            options.AsyncTimeout = 200;
            options.ConnectRetry = 1;
            return ConnectionMultiplexer.Connect(options);
        }

        [Fact]
        public async Task TwoInstances_ShareOneBudget()
        {
            var key = $"ep:rate:test:{Guid.NewGuid():N}";
            using var one = new RedisFixedWindowRateLimiter(_first, key, 5, TimeSpan.FromMinutes(1));
            using var two = new RedisFixedWindowRateLimiter(_second, key, 5, TimeSpan.FromMinutes(1));

            var acquired = 0;
            for (var i = 0; i < 4; i++)
                if ((await one.AcquireAsync()).IsAcquired) acquired++;
            for (var i = 0; i < 4; i++)
                if ((await two.AcquireAsync()).IsAcquired) acquired++;

            acquired.Should().Be(5, "the limit is for the fleet, not per instance");
        }

        [Fact]
        public async Task ARefusedRequest_CarriesHowLongToWait()
        {
            var key = $"ep:rate:test:{Guid.NewGuid():N}";
            using var limiter = new RedisFixedWindowRateLimiter(_first, key, 1, TimeSpan.FromSeconds(30));

            (await limiter.AcquireAsync()).IsAcquired.Should().BeTrue();
            var refused = await limiter.AcquireAsync();

            refused.IsAcquired.Should().BeFalse();
            refused.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter).Should().BeTrue();
            retryAfter.Should().BeGreaterThan(TimeSpan.Zero).And.BeLessThanOrEqualTo(TimeSpan.FromSeconds(30));
        }

        [Fact]
        public async Task TheBudget_ComesBackWhenTheWindowEnds()
        {
            var key = $"ep:rate:test:{Guid.NewGuid():N}";
            using var limiter = new RedisFixedWindowRateLimiter(_first, key, 1, TimeSpan.FromSeconds(3));

            (await limiter.AcquireAsync()).IsAcquired.Should().BeTrue();
            (await limiter.AcquireAsync()).IsAcquired.Should().BeFalse();

            await Task.Delay(3300);

            (await limiter.AcquireAsync()).IsAcquired.Should().BeTrue();
        }

        [Fact]
        public async Task TheKeyAlwaysExpires_SoACounterCannotLiveForever()
        {
            var key = $"ep:rate:test:{Guid.NewGuid():N}";
            using var limiter = new RedisFixedWindowRateLimiter(_first, key, 3, TimeSpan.FromMinutes(1));

            await limiter.AcquireAsync();

            var ttl = await _first.GetDatabase().KeyTimeToLiveAsync(key);
            ttl.Should().NotBeNull();
            ttl!.Value.Should().BeGreaterThan(TimeSpan.Zero).And.BeLessThanOrEqualTo(TimeSpan.FromMinutes(1));
        }

        [Fact]
        public async Task WhenRedisIsDown_TheLimiterFallsBackToALocalWindow_InsteadOfFailing()
        {
            using var dead = DeadRedis();
            using var limiter = new RedisFixedWindowRateLimiter(dead, "ep:rate:test:down", 2, TimeSpan.FromMinutes(1));

            (await limiter.AcquireAsync()).IsAcquired.Should().BeTrue();
            (await limiter.AcquireAsync()).IsAcquired.Should().BeTrue();
            (await limiter.AcquireAsync()).IsAcquired.Should().BeFalse("the local window still protects this instance");
        }

        [Fact]
        public void WhenRedisIsDown_TheLockoutTrackerKeepsCountingLocally()
        {
            using var dead = DeadRedis();
            var tracker = new RedisLoginAttemptTracker(
                dead, new MemoryLoginAttemptTracker(new MemoryCache(new MemoryCacheOptions()), recordMetrics: false));

            for (var i = 0; i < MemoryLoginAttemptTracker.MaxFailures; i++)
                tracker.RegisterFailure("down@test.io");

            tracker.IsLockedOut("down@test.io").Should().BeTrue();
            tracker.Reset("down@test.io");
            tracker.IsLockedOut("down@test.io").Should().BeFalse();
        }

        [Fact]
        public void WhenRedisIsDown_TheStatusCacheStillWorksLocally()
        {
            using var dead = DeadRedis();
            var cache = new RedisUserActivityCache(new MemoryCache(new MemoryCacheOptions()), dead);
            var userId = Guid.NewGuid();

            cache.Set(userId, new UserStatus(true, "Student"));
            cache.TryGet(userId, out _).Should().BeTrue();

            cache.Invalidate(userId);
            cache.TryGet(userId, out _).Should().BeFalse();
        }
    }
}
