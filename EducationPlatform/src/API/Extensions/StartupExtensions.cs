using System.Text;
using Application.Options;
using Asp.Versioning;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Npgsql;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace API.Extensions
{
    public static class StartupExtensions
    {
        public const string CorsPolicyName = "Frontend";

        /// <summary>
        /// Only the listed frontend origins may call the API from a browser. Production refuses to start without
        /// them instead of silently falling back to a localhost default.
        /// </summary>
        public static IServiceCollection AddFrontendCors(
            this IServiceCollection services,
            IConfiguration configuration,
            IHostEnvironment environment)
        {
            var origins = configuration.GetSection("CorsSettings:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();

            if (origins.Length == 0)
            {
                if (environment.IsProduction())
                    throw new InvalidOperationException(
                        "Missing configuration: CorsSettings:AllowedOrigins must list the frontend origin(s) in Production.");

                origins = new[] { "http://localhost:3000" };
            }

            services.AddCors(options =>
            {
                options.AddPolicy(CorsPolicyName, policy => policy
                    .WithOrigins(origins)
                    .AllowAnyMethod()
                    .AllowAnyHeader()
                    .AllowCredentials());
            });

            return services;
        }

        public static IServiceCollection AddJwtAuthentication(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(options =>
            {
                var jwt = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();

                var problems = jwt.Validate().ToList();
                if (problems.Count > 0)
                    throw new InvalidOperationException(string.Join(" ", problems));

                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = jwt.Issuer,
                    ValidAudience = jwt.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SecretKey)),
                    ClockSkew = TimeSpan.Zero
                };

                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        // The token comes from the Authorization header. Only the SignalR hubs may carry it in the query
                        // string, because browsers cannot set headers on a WebSocket. Request logging records the path
                        // only, never the query string, so the token stays out of the logs. A cookie is deliberately not
                        // accepted: browsers send cookies on their own, which would open the API to cross-site requests.
                        var accessToken = context.Request.Query["access_token"];
                        var path = context.HttpContext.Request.Path;

                        if (!string.IsNullOrEmpty(accessToken) &&
                            (path.StartsWithSegments("/authHub") || path.StartsWithSegments("/courseHub")))
                        {
                            context.Token = accessToken;
                        }

                        return Task.CompletedTask;
                    }
                };
            });

            return services;
        }

        /// <summary>
        /// Routes keep working without a version (<c>/api/orders</c>) and are also reachable as <c>/api/v1/orders</c>.
        /// Swagger only lists the versioned routes.
        /// </summary>
        public static IServiceCollection AddApiVersioningAndSwagger(this IServiceCollection services)
        {
            services.AddApiVersioning(options =>
            {
                options.DefaultApiVersion = new ApiVersion(1, 0);
                options.AssumeDefaultVersionWhenUnspecified = true;
                options.ReportApiVersions = true;
                options.ApiVersionReader = new UrlSegmentApiVersionReader();
            })
            .AddMvc()
            .AddApiExplorer(options =>
            {
                options.GroupNameFormat = "'v'VVV";
                options.SubstituteApiVersionInUrl = true;
            });

            services.AddEndpointsApiExplorer();
            services.AddSwaggerGen(c =>
            {
                c.SwaggerDoc("v1", new OpenApiInfo { Title = "Education Platform API", Version = "v1" });
                c.SwaggerDoc("v2", new OpenApiInfo
                {
                    Title = "Education Platform API",
                    Version = "v2",
                    Description = "Same endpoints as v1. Differences: an order that is paid is `Paid` (v1: `Pending`), and every error the controllers " +
                                  "produce is RFC 9457 problem details (v1 returns the `ApiResponse` envelope for a few of them)."
                });
                c.EnableAnnotations();
                c.OperationFilter<API.Swagger.ProblemResponsesOperationFilter>();

                var xmlDocs = Path.Combine(AppContext.BaseDirectory, "API.xml");
                if (File.Exists(xmlDocs))
                    c.IncludeXmlComments(xmlDocs);
                // Each document lists the routes of its own version only
                c.DocInclusionPredicate((document, api) =>
                    api.RelativePath?.StartsWith($"api/{document}/", StringComparison.OrdinalIgnoreCase) == true);

                // JWT Configuration for Swagger
                c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
                {
                    Description = "JWT Authorization header using the Bearer scheme. Example: \"Authorization: Bearer {token}\"",
                    Name = "Authorization",
                    In = ParameterLocation.Header,
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer"
                });

                // The requirement points at the scheme declared above, by name
                c.AddSecurityRequirement(document => new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference("Bearer", document)] = new List<string>()
                });
            });

            return services;
        }

        /// <summary>
        /// Exports traces and metrics over OTLP when <c>OpenTelemetry:OtlpEndpoint</c> is configured
        /// (Grafana Alloy, an OpenTelemetry Collector, Jaeger, ...). Does nothing otherwise.
        /// </summary>
        public static IServiceCollection AddObservability(this IServiceCollection services, IConfiguration configuration)
        {
            var endpoint = configuration["OpenTelemetry:OtlpEndpoint"];
            if (string.IsNullOrWhiteSpace(endpoint))
                return services;

            var otlpEndpoint = new Uri(endpoint);

            services.AddOpenTelemetry()
                .ConfigureResource(resource => resource.AddService(
                    configuration["OpenTelemetry:ServiceName"] ?? "education-platform-api"))
                .WithTracing(tracing => tracing
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    // One span per SQL command, and one per request handled by the mediator: a slow request shows where it waited
                    .AddNpgsql()
                    .AddSource(Application.Dispatching.Mediator.ActivitySourceName)
                    .AddOtlpExporter(o => o.Endpoint = otlpEndpoint))
                .WithMetrics(metrics => metrics
                    .AddMeter(Application.Common.PlatformMetrics.MeterName)
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddOtlpExporter(o => o.Endpoint = otlpEndpoint));

            return services;
        }
    }
}
