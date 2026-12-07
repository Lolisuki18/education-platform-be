using System.Collections.Concurrent;
using System.Diagnostics;
using Mediation;
using Microsoft.Extensions.DependencyInjection;

namespace Application.Dispatching
{
    /// <summary>
    /// Sends a request to its single handler through the registered pipeline behaviors, and publishes a notification to
    /// every handler one after the other (the first failure stops the rest and reaches the publisher, as in MediatR).
    /// </summary>
    public sealed class Mediator : IMediator
    {
        /// <summary>Name of the trace source: add it to the OpenTelemetry tracer to see one span per request handled.</summary>
        public const string ActivitySourceName = "EducationPlatform.Mediator";

        private static readonly ActivitySource ActivitySource = new(ActivitySourceName);
        private static readonly ConcurrentDictionary<Type, RequestInvoker> Invokers = new();

        private readonly IServiceProvider _services;

        public Mediator(IServiceProvider services)
        {
            _services = services;
        }

        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            var invoker = Invokers.GetOrAdd(
                request.GetType(),
                static type => (RequestInvoker)Activator.CreateInstance(
                    typeof(RequestInvoker<,>).MakeGenericType(type, typeof(TResponse)))!);

            // Nobody listening (no tracer configured): StartActivity returns null and this costs nothing
            using var activity = ActivitySource.StartActivity(request.GetType().Name);
            return Traced(activity, ((RequestInvoker<TResponse>)invoker).Invoke(request, _services, cancellationToken));
        }

        private static async Task<TResponse> Traced<TResponse>(Activity? activity, Task<TResponse> pending)
        {
            try
            {
                return await pending.ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
                activity?.AddTag("exception.type", ex.GetType().FullName);
                throw;
            }
        }

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest
            => Send((IRequest<Unit>)request, cancellationToken);

        public async Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification
        {
            ArgumentNullException.ThrowIfNull(notification);

            // The runtime type decides who is notified, so a notification passed as its interface still reaches its handlers
            var invoker = NotificationInvokers.GetOrAdd(
                notification.GetType(),
                static type => (NotificationInvoker)Activator.CreateInstance(typeof(NotificationInvoker<>).MakeGenericType(type))!);

            await invoker.Invoke(notification, _services, cancellationToken).ConfigureAwait(false);
        }

        private static readonly ConcurrentDictionary<Type, NotificationInvoker> NotificationInvokers = new();

        private abstract class NotificationInvoker
        {
            public abstract Task Invoke(INotification notification, IServiceProvider services, CancellationToken cancellationToken);
        }

        // Typed, so a handler's exception reaches the caller as it is (reflection would wrap it)
        private sealed class NotificationInvoker<TNotification> : NotificationInvoker where TNotification : INotification
        {
            public override async Task Invoke(INotification notification, IServiceProvider services, CancellationToken cancellationToken)
            {
                foreach (var handler in services.GetServices<INotificationHandler<TNotification>>())
                    await handler.Handle((TNotification)notification, cancellationToken).ConfigureAwait(false);
            }
        }

        private abstract class RequestInvoker { }

        private abstract class RequestInvoker<TResponse> : RequestInvoker
        {
            public abstract Task<TResponse> Invoke(IRequest<TResponse> request, IServiceProvider services, CancellationToken cancellationToken);
        }

        private sealed class RequestInvoker<TRequest, TResponse> : RequestInvoker<TResponse> where TRequest : IRequest<TResponse>
        {
            public override Task<TResponse> Invoke(IRequest<TResponse> request, IServiceProvider services, CancellationToken cancellationToken)
            {
                var handler = services.GetService<IRequestHandler<TRequest, TResponse>>()
                    ?? throw new InvalidOperationException($"No handler is registered for {typeof(TRequest).FullName}.");

                RequestHandlerDelegate<TResponse> pipeline = () => handler.Handle((TRequest)request, cancellationToken);

                // First registered = outermost, so wrap from the last one inwards
                foreach (var behavior in services.GetServices<IPipelineBehavior<TRequest, TResponse>>().Reverse())
                {
                    var next = pipeline;
                    var current = behavior;
                    pipeline = () => current.Handle((TRequest)request, next, cancellationToken);
                }

                return pipeline();
            }
        }
    }
}
