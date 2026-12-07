using System.Reflection;
using Mediation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Application.Dispatching
{
    public static class MediationServiceCollectionExtensions
    {
        /// <summary>Registers the mediator, every request and notification handler found in <paramref name="assembly"/>, and the open-generic behaviors in the order given.</summary>
        public static IServiceCollection AddMediation(this IServiceCollection services, Assembly assembly, params Type[] openBehaviors)
        {
            services.TryAddTransient<IMediator, Mediator>();
            services.TryAddTransient<ISender>(sp => sp.GetRequiredService<IMediator>());
            services.TryAddTransient<IPublisher>(sp => sp.GetRequiredService<IMediator>());

            foreach (var type in assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false }))
            {
                foreach (var contract in type.GetInterfaces().Where(IsHandlerContract))
                    services.AddTransient(contract, type);
            }

            foreach (var behavior in openBehaviors)
                services.AddTransient(typeof(IPipelineBehavior<,>), behavior);

            return services;
        }

        // IRequestHandler<TRequest> also counts as IRequestHandler<TRequest, Unit>, which is the contract the dispatcher resolves
        private static bool IsHandlerContract(Type contract) =>
            contract.IsGenericType &&
            (contract.GetGenericTypeDefinition() == typeof(IRequestHandler<,>) ||
             contract.GetGenericTypeDefinition() == typeof(INotificationHandler<>));
    }
}
