namespace Mediation
{
    // A small in-process mediator with the same shape as MediatR 12 (whose newer versions are commercially licensed),
    // so handlers, behaviors and domain events read the same. The dispatcher lives in Application/Mediation.

    /// <summary>Marker for every request.</summary>
    public interface IBaseRequest { }

    /// <summary>A request answered with <typeparamref name="TResponse"/>.</summary>
    public interface IRequest<out TResponse> : IBaseRequest { }

    /// <summary>A request without a result.</summary>
    public interface IRequest : IRequest<Unit> { }

    public interface IRequestHandler<in TRequest, TResponse> where TRequest : IRequest<TResponse>
    {
        Task<TResponse> Handle(TRequest request, CancellationToken cancellationToken);
    }

    /// <summary>Handler of a request without a result: implement the <see cref="Task"/>-returning <c>Handle</c>.</summary>
    public interface IRequestHandler<in TRequest> : IRequestHandler<TRequest, Unit> where TRequest : IRequest<Unit>
    {
        new Task Handle(TRequest request, CancellationToken cancellationToken);

        async Task<Unit> IRequestHandler<TRequest, Unit>.Handle(TRequest request, CancellationToken cancellationToken)
        {
            await Handle(request, cancellationToken).ConfigureAwait(false);
            return Unit.Value;
        }
    }

    public interface INotification { }

    public interface INotificationHandler<in TNotification> where TNotification : INotification
    {
        Task Handle(TNotification notification, CancellationToken cancellationToken);
    }

    public delegate Task<TResponse> RequestHandlerDelegate<TResponse>();

    /// <summary>Wraps a handler: behaviors registered first run outermost.</summary>
    public interface IPipelineBehavior<in TRequest, TResponse> where TRequest : notnull
    {
        Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken);
    }

    public interface ISender
    {
        Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default);
        Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest;
    }

    public interface IPublisher
    {
        Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification;
    }

    public interface IMediator : ISender, IPublisher { }

    /// <summary>The result of a request that has none.</summary>
    public readonly struct Unit : IEquatable<Unit>
    {
        public static readonly Unit Value = new();
        public static Task<Unit> Task { get; } = System.Threading.Tasks.Task.FromResult(Value);

        public bool Equals(Unit other) => true;
        public override bool Equals(object? obj) => obj is Unit;
        public override int GetHashCode() => 0;
        public override string ToString() => "()";
        public static bool operator ==(Unit left, Unit right) => true;
        public static bool operator !=(Unit left, Unit right) => false;
    }
}
