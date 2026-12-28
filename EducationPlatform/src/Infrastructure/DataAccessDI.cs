using Infrastructure.Implementation;
using Domain.Common.Interfaces;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Domain.AcademicManagement.Aggregate;
using Domain.AuditManagement.Aggregate;
using Domain.CourseManagement.Aggregate;
using Domain.EnrollmentManagement.Aggregate;
using Domain.IdentityManagement.Aggregate;
using Domain.OrderManagement.Aggregate;

namespace Infrastructure
{
    public static class InfrastructureDI
    {
        public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
        {
            // Get connection string
            // "Server" is the name older deployments use; "Default" is what the example config and EF tooling use
            var connectionString = configuration.GetConnectionString("Server") ?? configuration.GetConnectionString("Default");

            services.AddOptions<Application.Options.PayOSOptions>()
                .Bind(configuration.GetSection(Application.Options.PayOSOptions.SectionName))
                .ValidateDataAnnotations()
                .ValidateOnStart();

            services.AddSingleton<Microsoft.Extensions.Options.IValidateOptions<Application.Options.JwtOptions>, Application.Options.JwtOptionsValidator>();
            services.AddOptions<Application.Options.JwtOptions>()
                .Bind(configuration.GetSection(Application.Options.JwtOptions.SectionName))
                .ValidateOnStart();

            services.AddOptions<Application.Options.CachingOptions>()
                .Bind(configuration.GetSection(Application.Options.CachingOptions.SectionName));

            services.AddOptions<Application.Options.MediaOptions>()
                .Bind(configuration.GetSection(Application.Options.MediaOptions.SectionName));

            services.AddSingleton(TimeProvider.System);
            services.AddSingleton<Infrastructure.Services.HmacMediaUrlSigner>();
            services.AddSingleton<Application.Interface.IMediaUrlSigner>(sp => new Infrastructure.Services.CloudinaryMediaUrlSigner(
                sp.GetRequiredService<Infrastructure.Services.HmacMediaUrlSigner>(),
                Infrastructure.Services.CloudinaryFactory.TryCreate(sp.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()),
                sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<Application.Options.MediaOptions>>()));

            services.AddOptions<Application.Options.EmailOptions>()
                .Bind(configuration.GetSection(Application.Options.EmailOptions.SectionName));

            services.AddOptions<Application.Options.RetentionOptions>()
                .Bind(configuration.GetSection(Application.Options.RetentionOptions.SectionName));

            services.AddOptions<Application.Options.UploadOptions>()
                .Bind(configuration.GetSection(Application.Options.UploadOptions.SectionName));

            services.AddScoped<Infrastructure.Persistence.Interceptors.DomainEventDispatcherInterceptor>();
            services.AddSingleton<Infrastructure.Persistence.Interceptors.EnrollmentVersionPinInterceptor>();

            services.AddDbContext<EducationPlatformDBContext>((sp, options) =>
            {
                var interceptor = sp.GetRequiredService<Infrastructure.Persistence.Interceptors.DomainEventDispatcherInterceptor>();
                options.UseNpgsql(connectionString)
                       // The dispatcher goes first: the handlers of the events it raises may add the enrollments to pin
                       .AddInterceptors(interceptor, sp.GetRequiredService<Infrastructure.Persistence.Interceptors.EnrollmentVersionPinInterceptor>())
                       .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning));
            });

            services.AddScoped<Application.Interface.IApplicationDBContext>(sp => sp.GetRequiredService<EducationPlatformDBContext>());

            services.AddScoped<IAuditRepository, AuditLogRepository>();
            services.AddScoped<Domain.NotificationManagement.Aggregate.INotificationRepository, NotificationRepository>();
            services.AddScoped<ICourseRepository, CourseRepository>();
            services.AddScoped<IComplaintRepository, ComplaintRepository>();
            services.AddScoped<ICourseReviewRepository, CourseReviewRepository>();
            services.AddScoped<IEnrollmentRepository, EnrollmentRepository>();
            services.AddScoped<IAssignmentSubmissionRepository, AssignmentSubmissionRepository>();
            services.AddSingleton<Application.Interface.IVirusScanner, Infrastructure.Services.ClamAvScanner>();
            services.AddScoped<ICertificateRepository, CertificateRepository>();
            services.AddScoped<IWishlistRepository, WishlistRepository>();
            services.AddScoped<ILessonNoteRepository, LessonNoteRepository>();
            services.AddScoped<Domain.DiscussionManagement.Aggregate.ILessonQuestionRepository, LessonQuestionRepository>();
            services.AddScoped<IGradeRepository, GradeRepository>();
            services.AddScoped<IOrderRepository, OrderRepository>();
            services.AddScoped<IDuplicatePaymentRepository, DuplicatePaymentRepository>();
            services.AddScoped<IRefundRequestRepository, RefundRequestRepository>();
            services.AddScoped<Domain.OrderManagement.Aggregate.IBundleRepository, BundleRepository>();
            services.AddScoped<ICouponRepository, CouponRepository>();
            services.AddScoped<IPolicyRepository, PolicyRepository>();
            services.AddScoped<ISubjectRepository, SubjectRepository>();
            services.AddScoped<IUserRepository, UserRepository>();
            services.AddScoped<IUnitOfWork, UnitOfWork>();
            services.AddScoped<Infrastructure.Services.AfterCommitQueue>();
            services.AddScoped<Application.Interface.IAfterCommitQueue>(sp => sp.GetRequiredService<Infrastructure.Services.AfterCommitQueue>());

            // ----- Application Services -----
            services.AddHttpContextAccessor();
            services.AddScoped<Application.Interface.ICurrentUser, Infrastructure.Services.CurrentUser>();
            services.AddScoped<Application.Interface.ITokenService, Infrastructure.Services.JwtTokenService>();
            services.AddMemoryCache();

            // With Redis the state that must be the same on every instance (login lockouts, account status changes)
            // is shared; without it each instance keeps its own, which is fine for a single instance.
            var redisConnection = configuration["Redis:ConnectionString"];
            if (!string.IsNullOrWhiteSpace(redisConnection))
            {
                services.AddSingleton<StackExchange.Redis.IConnectionMultiplexer>(_ =>
                {
                    // Keep retrying in the background instead of failing the start-up when Redis is a little late
                    var options = StackExchange.Redis.ConfigurationOptions.Parse(redisConnection);
                    options.AbortOnConnectFail = false;
                    return StackExchange.Redis.ConnectionMultiplexer.Connect(options);
                });
                services.AddSingleton(sp => new Infrastructure.Services.MemoryLoginAttemptTracker(
                    sp.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>(), recordMetrics: false));
                services.AddSingleton<Application.Interface.ILoginAttemptTracker, Infrastructure.Services.RedisLoginAttemptTracker>();
                services.AddSingleton<Application.Interface.IUserActivityCache, Infrastructure.Services.RedisUserActivityCache>();
            }
            else
            {
                services.AddSingleton<Application.Interface.ILoginAttemptTracker, Infrastructure.Services.MemoryLoginAttemptTracker>();
                services.AddSingleton<Application.Interface.IUserActivityCache, Infrastructure.Services.MemoryUserActivityCache>();
            }

            services.AddScoped<Application.Interface.IPersonalDataReader, Infrastructure.Services.PersonalDataReader>();
            if (configuration.GetValue("PayOS:UseFakeGateway", false))
                services.AddScoped<Application.Interface.IPaymentService, Infrastructure.Services.FakePaymentService>();
            else
                services.AddScoped<Application.Interface.IPaymentService, Infrastructure.Services.PayOSPaymentService>();
            services.AddScoped<Application.Interface.IPayOSSignatureVerifier, Infrastructure.Services.PayOSSignatureVerifier>();
            // E-mails are stored in a database outbox and sent by a background service: SMTP trouble never reaches
            // the request, and nothing is lost when the process restarts
            services.AddSingleton<Infrastructure.Services.Email.EmailOutboxSignal>();
            services.AddSingleton<Infrastructure.Services.Email.IEmailOutbox, Infrastructure.Services.Email.DatabaseEmailOutbox>();
            services.AddSingleton<Infrastructure.Services.Email.IEmailSender, Infrastructure.Services.Email.SmtpEmailSender>();
            services.AddScoped<Application.Interface.IEmailService, Infrastructure.Services.Email.QueuedEmailService>();
            services.AddHostedService<Infrastructure.Services.Email.EmailDispatchService>();
            // INotificationService (in-app + SignalR + e-mail) lives in the API project, next to the hubs it pushes to

            services.AddScoped<Application.Interface.IStorageService, Infrastructure.Services.StorageService>();

            // Register background services
            services.AddHostedService<Infrastructure.Services.StorageCleanupService>();
            services.AddHostedService<Infrastructure.Services.CourseVersionCleanupService>();

            // Always registered; each job checks its own switch (Retention:Enabled, Orders:ExpiredOrderCleanupEnabled)
            // when it starts, so configuration added after registration is honoured
            services.AddHostedService<Infrastructure.Services.DataRetentionService>();
            services.AddHostedService<Infrastructure.Services.ExpiredOrderCleanupService>();
            services.AddHostedService<Infrastructure.Services.StudyReminderService>();

            return services;
        }
    }
}

