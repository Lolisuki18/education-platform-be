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
    /// Two "instances" (separate in-memory caches and Redis connections) must behave like one: a lock or an account
    /// change made through the first is seen by the second.
    /// </summary>
    public class RedisSharedStateTests : IAsyncLifetime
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

        private static RedisLoginAttemptTracker NewTracker(IConnectionMultiplexer redis) =>
            new(redis, new MemoryLoginAttemptTracker(new MemoryCache(new MemoryCacheOptions()), recordMetrics: false));

        [Fact]
        public void LoginFailures_AreCountedAcrossInstances()
        {
            var one = NewTracker(_first);
            var two = NewTracker(_second);

            for (var i = 0; i < MemoryLoginAttemptTracker.MaxFailures - 1; i++)
                one.RegisterFailure("a@b.c");
            two.IsLockedOut("a@b.c").Should().BeFalse();

            two.RegisterFailure("a@b.c");

            one.IsLockedOut("a@b.c").Should().BeTrue();
            two.IsLockedOut("a@b.c").Should().BeTrue();
            one.IsLockedOut("someone-else@b.c").Should().BeFalse();
        }

        [Fact]
        public void LoginFailures_HonourACustomLimit_IgnoreCase_AndCanBeReset()
        {
            var tracker = NewTracker(_first);

            for (var i = 0; i < 3; i++)
                tracker.RegisterFailure("  Case@Test.IO ");

            tracker.IsLockedOut("case@test.io", 3).Should().BeTrue();
            tracker.IsLockedOut("case@test.io", 4).Should().BeFalse();

            tracker.Reset("CASE@test.io");
            tracker.IsLockedOut("case@test.io", 1).Should().BeFalse();
        }

        [Fact]
        public void LoginFailures_ExpireOnTheKeyItself()
        {
            var tracker = NewTracker(_first);
            tracker.RegisterFailure("ttl@test.io");

            var ttl = _first.GetDatabase().KeyTimeToLive("ep:login-failures:ttl@test.io");

            ttl.Should().NotBeNull();
            ttl!.Value.Should().BeGreaterThan(TimeSpan.FromMinutes(9)).And.BeLessThanOrEqualTo(MemoryLoginAttemptTracker.LockoutDuration);
        }

        [Fact]
        public async Task InvalidatingAnAccountOnOneInstance_DropsItFromTheOther()
        {
            var one = new RedisUserActivityCache(new MemoryCache(new MemoryCacheOptions()), _first);
            var two = new RedisUserActivityCache(new MemoryCache(new MemoryCacheOptions()), _second);
            var userId = Guid.NewGuid();

            one.Set(userId, new UserStatus(true, "Student"));
            two.Set(userId, new UserStatus(true, "Student"));

            one.Invalidate(userId);

            one.TryGet(userId, out _).Should().BeFalse();

            // The message travels through Redis, so give it a moment
            var dropped = false;
            for (var i = 0; i < 50 && !dropped; i++)
            {
                dropped = !two.TryGet(userId, out _);
                if (!dropped)
                    await Task.Delay(100);
            }

            dropped.Should().BeTrue("the other instance must not keep serving a status that was just changed");
        }

        [Fact]
        public void AnEntryIsServedLocally_WithoutTouchingRedis()
        {
            var cache = new RedisUserActivityCache(new MemoryCache(new MemoryCacheOptions()), _first);
            var userId = Guid.NewGuid();

            cache.Set(userId, new UserStatus(false, "Teacher"));

            cache.TryGet(userId, out var status).Should().BeTrue();
            status.IsActive.Should().BeFalse();
            status.Role.Should().Be("Teacher");
        }
    }
}
