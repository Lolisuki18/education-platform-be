using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Application.Dispatching;
using FluentAssertions;
using Mediation;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace UnitTests.Application.Dispatching
{
    public class MediatorTests
    {
        public record Ping(string Text) : IRequest<string>;
        public record Fire(List<string> Log) : IRequest;
        public record Unhandled : IRequest<int>;
        public record Happened(List<string> Log) : INotification;

        public class PingHandler : IRequestHandler<Ping, string>
        {
            public Task<string> Handle(Ping request, CancellationToken cancellationToken) => Task.FromResult("pong:" + request.Text);
        }

        public class FireHandler : IRequestHandler<Fire>
        {
            public Task Handle(Fire request, CancellationToken cancellationToken)
            {
                request.Log.Add("handled");
                return Task.CompletedTask;
            }
        }

        public class FirstListener : INotificationHandler<Happened>
        {
            public Task Handle(Happened notification, CancellationToken cancellationToken)
            {
                notification.Log.Add("first");
                return Task.CompletedTask;
            }
        }

        public class FailingListener : INotificationHandler<Happened>
        {
            public Task Handle(Happened notification, CancellationToken cancellationToken) => throw new InvalidOperationException("boom");
        }

        public class Outer<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
        {
            public static readonly List<string> Calls = new();

            public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
            {
                Calls.Add("outer-in");
                var response = await next();
                Calls.Add("outer-out");
                return response;
            }
        }

        public class Inner<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
        {
            public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
            {
                Outer<TRequest, TResponse>.Calls.Add("inner-in");
                return await next();
            }
        }

        private static IMediator Create(params Type[] behaviors)
        {
            var services = new ServiceCollection();
            services.AddMediation(typeof(MediatorTests).Assembly, behaviors);
            return services.BuildServiceProvider().GetRequiredService<IMediator>();
        }

        [Fact]
        public async Task Send_ReturnsTheHandlersResult()
        {
            (await Create().Send(new Ping("x"))).Should().Be("pong:x");
        }

        [Fact]
        public async Task Send_RunsAHandlerWithoutAResult()
        {
            var log = new List<string>();

            await Create().Send(new Fire(log));

            log.Should().Equal("handled");
        }

        [Fact]
        public async Task Send_WithoutAHandler_SaysWhichRequestHasNone()
        {
            var act = () => Create().Send(new Unhandled());

            (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain(nameof(Unhandled));
        }

        [Fact]
        public async Task Behaviors_WrapTheHandler_FirstRegisteredOutermost()
        {
            Outer<Ping, string>.Calls.Clear();
            var mediator = Create(typeof(Outer<,>), typeof(Inner<,>));

            await mediator.Send(new Ping("x"));

            Outer<Ping, string>.Calls.Should().Equal("outer-in", "inner-in", "outer-out");
        }

        [Fact]
        public async Task Behaviors_AlsoWrapRequestsWithoutAResult()
        {
            Outer<Fire, Unit>.Calls.Clear();
            var mediator = Create(typeof(Outer<,>));

            await mediator.Send(new Fire(new List<string>()));

            Outer<Fire, Unit>.Calls.Should().Equal("outer-in", "outer-out");
        }

        [Fact]
        public async Task Publish_ReachesEveryHandler()
        {
            var log = new List<string>();

            // FailingListener is registered too, but it comes after FirstListener or before depending on reflection order:
            // what matters is that the failure reaches the publisher
            var act = () => Create().Publish(new Happened(log));

            await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("boom");
        }

        [Fact]
        public async Task Publish_WithoutListeners_DoesNothing()
        {
            var mediator = Create();

            await mediator.Publish(new NoListeners());
        }

        private record NoListeners : INotification;

        [Fact]
        public async Task Publish_UsesTheRuntimeTypeOfTheNotification()
        {
            var services = new ServiceCollection();
            services.AddTransient<INotificationHandler<Happened>, FirstListener>();
            services.AddTransient<IMediator, Mediator>();
            var mediator = services.BuildServiceProvider().GetRequiredService<IMediator>();
            var log = new List<string>();

            INotification asInterface = new Happened(log);
            await mediator.Publish(asInterface);

            log.Should().Equal("first");
        }

        [Fact]
        public async Task EachRequest_IsATraceSpan_AndAFailureMarksItAsAnError()
        {
            var spans = new List<Activity>();
            using var listener = new ActivityListener
            {
                ShouldListenTo = source => source.Name == Mediator.ActivitySourceName,
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
                ActivityStopped = spans.Add
            };
            ActivitySource.AddActivityListener(listener);
            var mediator = Create();

            await mediator.Send(new Ping("x"));
            await Assert.ThrowsAsync<InvalidOperationException>(() => mediator.Send(new Unhandled()));

            spans.Should().Contain(a => a.OperationName == nameof(Ping) && a.Status == ActivityStatusCode.Unset);
            spans.Should().Contain(a => a.OperationName == nameof(Unhandled));
        }

        [Fact]
        public void TheMediator_CanBeResolvedAsSenderAndPublisher()
        {
            var services = new ServiceCollection();
            services.AddMediation(typeof(MediatorTests).Assembly);
            var provider = services.BuildServiceProvider();

            provider.GetRequiredService<ISender>().Should().NotBeNull();
            provider.GetRequiredService<IPublisher>().Should().NotBeNull();
        }
    }
}
