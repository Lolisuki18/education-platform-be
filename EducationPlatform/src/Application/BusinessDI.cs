using Application.Dispatching;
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

            // Requests, notifications and the pipeline (validation runs first, then caching, then security events)
            services.AddMediation(typeof(ApplicationDI).Assembly,
                typeof(Common.Behaviors.ValidationBehavior<,>),
                typeof(Common.Behaviors.CachingBehavior<,>),
                typeof(Common.Behaviors.SecurityEventBehavior<,>));

            // Register FluentValidation
            services.AddValidatorsFromAssembly(typeof(ApplicationDI).Assembly);

            // Register services
            services.AddScoped<Features.Courses.Editing.ReleasedFileCleaner>();


            return services;
        }
    }
}
