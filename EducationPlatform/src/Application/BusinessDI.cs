using Application.Mapping;

using Application.Interface;
using Microsoft.Extensions.DependencyInjection;
using FluentValidation;

namespace Application
{
    public static class ApplicationDI
    {
        public static IServiceCollection AddApplication(this IServiceCollection services)
        {
            services.AddSingleton<IMapper, GeneratedMapper>();

            // Register MediatR
            services.AddMediatR(cfg =>
            {
                cfg.RegisterServicesFromAssembly(typeof(ApplicationDI).Assembly);
                cfg.AddOpenBehavior(typeof(Common.Behaviors.ValidationBehavior<,>));
                cfg.AddOpenBehavior(typeof(Common.Behaviors.CachingBehavior<,>));
                cfg.AddOpenBehavior(typeof(Common.Behaviors.SecurityEventBehavior<,>));
            });

            // Register FluentValidation
            services.AddValidatorsFromAssembly(typeof(ApplicationDI).Assembly);

            // Register services


            return services;
        }
    }
}
