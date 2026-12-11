using API.ExceptionHandlers;
using API.Extensions;
using API.Hubs;
using API.Middlewares;
using Application;
using Infrastructure;
using Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.FileProviders;
using Serilog;

// Container health probe (the image has no curl): `dotnet API.dll --healthcheck`
if (args.Contains("--healthcheck"))
{
    return await API.Helpers.HealthProbe.RunAsync(Environment.GetEnvironmentVariable("ASPNETCORE_URLS"));
}

var builder = WebApplication.CreateBuilder(args);

// A gateway that takes no money is for load tests only: never let it reach real students
if (builder.Environment.IsProduction() && builder.Configuration.GetValue("PayOS:UseFakeGateway", false))
    throw new InvalidOperationException("PayOS:UseFakeGateway must not be enabled in Production.");

// The server software and version are nobody's business
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

// 1. Core Configuration
// Dates are UTC moments (see UtcDateTimeConverter), so Npgsql's strict timestamp handling is used

builder.Host.UseSerilog((context, services, configuration) =>
{
    configuration
        .ReadFrom.Configuration(context.Configuration)
        .Enrich.FromLogContext()
        .Enrich.WithMachineName()
        .WriteTo.Console(outputTemplate:
            "[{Timestamp:HH:mm:ss} {Level:u3}] ({CorrelationId}) {Message:lj}{NewLine}{Exception}");

    // Logs travel with the traces when an OTLP endpoint is set: every entry carries the TraceId/SpanId of the request,
    // so a log line in Loki links to its trace in Tempo
    var otlpEndpoint = context.Configuration["OpenTelemetry:OtlpEndpoint"];
    if (!string.IsNullOrWhiteSpace(otlpEndpoint))
    {
        configuration.WriteTo.OpenTelemetry(options =>
        {
            options.Endpoint = otlpEndpoint;
            options.Protocol = Serilog.Sinks.OpenTelemetry.OtlpProtocol.Grpc;
            options.ResourceAttributes = new Dictionary<string, object>
            {
                ["service.name"] = context.Configuration["OpenTelemetry:ServiceName"] ?? "education-platform-api"
            };
        });
    }

    // Containers log to the console only (the log shipper collects it); a file is for local development
    if (context.Configuration.GetValue("Logging:File:Enabled", context.HostingEnvironment.IsDevelopment()))
    {
        configuration.WriteTo.File("logs/log-.txt",
            rollingInterval: RollingInterval.Day,
            retainedFileCountLimit: 14,
            outputTemplate:
            "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] ({CorrelationId}) {Message:lj}{NewLine}{Exception}");
    }
});

// 2. Web API Services
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ValidationExceptionHandler>();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(API.Helpers.Policies.AdminOnly, policy => policy.RequireRole("Admin"));

    // Secure by default: an endpoint without an explicit [Authorize] / [AllowAnonymous] requires a signed-in user,
    // so forgetting the attribute on a new endpoint closes it instead of leaving it open.
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
});

builder.Services.AddForwardedHeadersSupport(builder.Configuration);
builder.Services.AddApiRateLimiting(builder.Configuration);
builder.Services.AddResponseOptimizations(builder.Configuration);

// No SslProtocols override: the operating system picks the best protocol (TLS 1.3 where available, never an obsolete one)
builder.Services.AddHttpClient("PayOSClient");

// 3. CORS (Flutter Web / Swagger UI)
builder.Services.AddFrontendCors(builder.Configuration, builder.Environment);

// 4. Dependency Injection (Layered)
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApplication();

builder.Services.AddOptions<Application.Options.RefundOptions>()
    .Bind(builder.Configuration.GetSection(Application.Options.RefundOptions.SectionName));
builder.Services.AddOptions<Application.Options.NotificationOptions>()
    .Bind(builder.Configuration.GetSection(Application.Options.NotificationOptions.SectionName));
builder.Services.AddScoped<Domain.Common.Interfaces.INotificationService, API.Services.HubNotificationService>();

// "ready" checks decide whether the instance can serve traffic; liveness (/healthz) deliberately checks nothing
var healthChecks = builder.Services.AddHealthChecks()
    .AddDbContextCheck<EducationPlatformDBContext>("database", tags: new[] { "ready" });
if (!string.IsNullOrWhiteSpace(builder.Configuration["Redis:ConnectionString"]))
    healthChecks.AddCheck<API.Helpers.RedisHealthCheck>("redis", tags: new[] { "ready" });

// 5. JWT Authentication, API versioning & Swagger, SignalR, telemetry
builder.Services.AddJwtAuthentication(builder.Configuration);
builder.Services.AddApiVersioningAndSwagger();
var signalR = builder.Services.AddSignalR();
var redisConnectionString = builder.Configuration["Redis:ConnectionString"];
if (!string.IsNullOrWhiteSpace(redisConnectionString))
{
    // Several instances: a notification sent from one reaches the users connected to the others
    signalR.AddStackExchangeRedis(redisConnectionString, options =>
    {
        options.Configuration.ChannelPrefix = StackExchange.Redis.RedisChannel.Literal("education-platform");
        options.Configuration.AbortOnConnectFail = false;
    });
}
builder.Services.AddObservability(builder.Configuration);

// BUILD THE APP
var app = builder.Build();

var logger = app.Services.GetRequiredService<ILogger<Program>>();

// Without a trusted proxy the app sees the proxy's address for every visitor: all anonymous clients then share
// one rate-limit bucket (e.g. 10 logins per minute for the whole platform).
if (app.Environment.IsProduction()
    && !app.Configuration.GetValue("ForwardedHeaders:TrustAll", false)
    && (app.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? Array.Empty<string>()).Length == 0
    && (app.Configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? Array.Empty<string>()).Length == 0)
{
    logger.LogWarning(
        "No trusted proxy is configured (ForwardedHeaders:KnownProxies / KnownNetworks / TrustAll). " +
        "Behind a reverse proxy or load balancer every client will share the proxy's IP address and one rate-limit bucket.");
}

// 6. DB Migration & Seeding.
// Run `dotnet API.dll --migrate` as a one-off job (init container / release step) and set
// Database:AutoMigrate=false to keep migrations out of the instances that serve traffic.
if (args.Contains("--migrate"))
{
    await DatabaseInitializer.InitializeAsync(app.Services, logger);
    return 0;
}

if (app.Configuration.GetValue("Database:AutoMigrate", true))
{
    await DatabaseInitializer.InitializeAsync(app.Services, logger);
}

// 7. Middleware Pipeline
app.UseForwardedHeaders();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseSerilogRequestLogging();

app.UseExceptionHandler();

// Before the static files and the output cache, so everything text-like leaves compressed
app.UseResponseCompression();

if (app.Configuration.GetValue("Swagger:Enabled", app.Environment.IsDevelopment()))
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "Education Platform API v1");
        c.SwaggerEndpoint("/swagger/v2/swagger.json", "Education Platform API v2");
        c.RoutePrefix = string.Empty; // Set Swagger as the root page
    });
}

if (app.Configuration.GetValue("Security:UseHttpsRedirection", !app.Environment.IsDevelopment()))
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

// 8. Storage & Media Files
var storageRootPath = builder.Configuration["Storage:RootPath"];
if (string.IsNullOrWhiteSpace(storageRootPath))
{
    throw new InvalidOperationException("Missing configuration: Storage:RootPath");
}

// Auto-create the storage directory if it doesn't exist
if (!Directory.Exists(storageRootPath))
{
    Directory.CreateDirectory(storageRootPath);
    logger.LogInformation("Created storage directory: {StorageRootPath}", storageRootPath);
}

app.UseStaticFiles();

// Uploaded lesson videos need a signed link; everything else under /media stays public
app.UseMiddleware<ProtectedMediaMiddleware>();
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(storageRootPath),
    RequestPath = "/media"
});

app.UseRouting();

app.UseCors(StartupExtensions.CorsPolicyName);

app.UseAuthentication();

// After authentication so limits can be kept per user; before the user lookup so rejected requests stay cheap
app.UseRateLimiter();

app.UseMiddleware<API.Helpers.UserActiveMiddleware>();
app.UseAuthorization();

// After CORS, routing and authentication: the cache policy needs to know whether the caller is signed in
app.UseOutputCache();

// 9. Endpoints & Hubs
app.MapControllers();
app.MapHub<AuthHub>("/authHub");
app.MapHub<CourseHub>("/courseHub");
app.MapGet("/", () => "API is running successfully!").AllowAnonymous();

// Liveness: the process is up (no dependencies checked, so a database blip does not restart the container)
app.MapHealthChecks("/healthz", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();

// Readiness: dependencies are reachable, safe to route traffic here
app.MapHealthChecks("/readiness", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") }).AllowAnonymous();

app.Run();
return 0;

public partial class Program { }
