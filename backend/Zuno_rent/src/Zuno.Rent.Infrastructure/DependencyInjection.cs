using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Zuno.Rent.Application.Common;
using Zuno.Rent.Infrastructure.Persistence;
using Zuno.Rent.Infrastructure.Services;

namespace Zuno.Rent.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "RentDatabase";

    public const string MigrateOnStartupKey = "Database:MigrateOnStartup";

    public static IServiceCollection AddRentInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<AuditInterceptor>();

        services.AddOptions<RentSettings>()
            .Bind(configuration.GetSection(RentSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        // Uploads on the local disk, or in an S3-compatible bucket that survives deploys. A bucket with
        // a setting missing fails at boot, not at someone's first upload.
        services.AddOptions<RentFileStorageSettings>()
            .Bind(configuration.GetSection(RentFileStorageSettings.SectionName))
            .Validate(
                s => s.UsesS3 || string.Equals(s.Provider, Storage.FileStorageProviders.Local, StringComparison.OrdinalIgnoreCase),
                $"FileStorage:Provider must be {Storage.FileStorageProviders.Local} or {Storage.FileStorageProviders.S3}.")
            .Validate(
                s => !s.UsesS3 || s.S3.Missing().Count == 0,
                "FileStorage:Provider S3 needs FileStorage:S3:Bucket, AccessKeyId, SecretAccessKey and PublicBaseUrl.")
            .ValidateOnStart();
        if (configuration.GetSection(RentFileStorageSettings.SectionName).Get<RentFileStorageSettings>() is { UsesS3: true } s3Storage)
        {
            services.AddSingleton(_ => Storage.S3Requests.Client(s3Storage.S3));
            services.AddScoped<Storage.IUploadStore, Storage.S3UploadStore>();
        }
        else
        {
            services.AddScoped<Storage.IUploadStore, Storage.LocalUploadStore>();
        }
        services.AddOptions<ServiceApiSettings>()
            .Bind(configuration.GetSection(ServiceApiSettings.SectionName));

        // Names come from the Service API, asked with the caller's own login.
        services.AddHttpClient<IServiceDirectory, ServiceDirectory>();

        // The plan over all three areas lives in the Service API; it is asked before a listing goes live.
        services.AddHttpClient<IServicePlanGate, ServicePlanGate>();

        // Online payments. Simulated collection takes no money, so it is refused outside Development.
        services.AddOptions<RentPaymentSettings>()
            .Bind(configuration.GetSection(RentPaymentSettings.SectionName))
            .Validate<IHostEnvironment>(
                (settings, environment) => !settings.SimulateCollection || environment.IsDevelopment(),
                "RentPayments:SimulateCollection must be false outside Development: it marks payments as made without taking money.")
            .ValidateOnStart();

        // One merchant account for the whole platform: without Rent keys of its own, Rent takes
        // payments with the Service API's Razorpay keys (same secrets store, same host settings).
        services.PostConfigure<RentPaymentSettings>(settings =>
        {
            if (string.IsNullOrWhiteSpace(settings.KeyId) && string.IsNullOrWhiteSpace(settings.KeySecret))
            {
                settings.KeyId = configuration["Razorpay:KeyId"] ?? string.Empty;
                settings.KeySecret = configuration["Razorpay:KeySecret"] ?? string.Empty;
            }
        });
        services.AddHttpClient<IRentPaymentGateway, RazorpayRentGateway>((sp, client) =>
        {
            client.BaseAddress = new Uri(sp.GetRequiredService<IOptions<RentPaymentSettings>>().Value.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(15);
        });

        // The code a customer's mobile is checked with before a rent booking. Test hands the code back
        // to show (local runs and tests); Firebase has the app get Google's signed proof, checked here
        // against Google's public keys. An unknown mode, or Firebase without its project, is refused at
        // start rather than letting bookings through unchecked.
        services.AddOptions<PhoneOtpSettings>()
            .Bind(configuration.GetSection(PhoneOtpSettings.SectionName))
            .ValidateDataAnnotations()
            .Validate(
                PhoneOtpModes.IsValid,
                $"PhoneOtp:Mode must be {PhoneOtpModes.Test} or {PhoneOtpModes.Firebase}, and {PhoneOtpModes.Firebase} needs PhoneOtp:FirebaseProjectId.")
            .ValidateOnStart();

        // Fast2Sms was removed in 1.26. A host still set to it runs as Test (the code shown in the
        // app, as before that provider) instead of refusing to start, until it is changed to Firebase.
        services.PostConfigure<PhoneOtpSettings>(settings =>
        {
            if (string.Equals(settings.Mode, PhoneOtpModes.RemovedFast2Sms, StringComparison.OrdinalIgnoreCase))
            {
                settings.Mode = PhoneOtpModes.Test;
            }
        });
        services.AddSingleton<IPhoneOtpSender, TestPhoneOtpSender>();
        services.AddHttpClient(nameof(FirebasePhoneProof), client => client.Timeout = TimeSpan.FromSeconds(10));

        // One instance, so Google's keys are fetched once and kept as long as Google says they last.
        services.AddSingleton<IFirebasePhoneProof>(sp => new FirebasePhoneProof(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(FirebasePhoneProof)),
            sp.GetRequiredService<IOptions<PhoneOtpSettings>>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<FirebasePhoneProof>>()));

        // Lets go of app bookings whose advance was not paid in time.
        services.AddHostedService<AdvanceLapseService>();

        // Rent news reaches Zuno's one bell in the Service API, through the key the APIs share. Queued
        // and sent in the background; with no address or key it is skipped quietly.
        services.Configure<ServiceNotificationSettings>(options =>
        {
            options.BaseUrl = configuration[$"{ServiceApiSettings.SectionName}:BaseUrl"] ?? string.Empty;
            options.Key = configuration["InternalApi:Key"] ?? string.Empty;
        });
        services.AddHttpClient(AreaNotificationSender.ClientName, client => client.Timeout = TimeSpan.FromSeconds(60));
        services.AddSingleton<QueuedAreaNotifier>();
        services.AddSingleton<IAreaNotifier>(sp => sp.GetRequiredService<QueuedAreaNotifier>());
        services.AddHostedService<AreaNotificationSender>();

        // Admin changes made here go to the one admin action log in the Service API, the same way.
        services.AddSingleton<AdminActionReporter>();
        services.AddHostedService<AdminActionSender>();

        // Blocks live in the Service API; a message here asks it first, briefly.
        services.AddHttpClient(ServiceMessageBlocks.ClientName, client => client.Timeout = TimeSpan.FromSeconds(10));
        services.AddScoped<IMessageBlocks, ServiceMessageBlocks>();

        // Read when the context is first built, not here, so a test host's own connection string is
        // the one used.
        services.AddDbContext<RentDbContext>((serviceProvider, options) =>
        {
            var config = serviceProvider.GetRequiredService<IConfiguration>();
            var connectionString = config.GetConnectionString(ConnectionStringName)
                ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' was not found.");

            // A bounded pool per instance, so one busy instance cannot take every connection the
            // server has. An explicit pool size in the connection string still wins.
            var builder = new NpgsqlConnectionStringBuilder(connectionString);
            if (!connectionString.Contains("Maximum Pool Size", StringComparison.OrdinalIgnoreCase)
                && !connectionString.Contains("MaxPoolSize", StringComparison.OrdinalIgnoreCase))
            {
                builder.MaxPoolSize = config.GetValue("Database:MaxPoolSize", 20);
            }

            // Split queries: an item's photos and districts load as one small query each instead of
            // one join whose rows multiply.
            options.UseNpgsql(builder.ConnectionString, npgsql => npgsql.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(serviceProvider.GetRequiredService<AuditInterceptor>());
        });

        services.AddScoped<IRentDbContext>(sp => sp.GetRequiredService<RentDbContext>());
        services.AddScoped<IRentMediaStorage, RentMediaStorage>();

        return services;
    }

    /// <summary>
    /// Brings the Rent database up to date before the API takes traffic. Switched by
    /// <c>Database:MigrateOnStartup</c>. Not caught: a failed migration stops the new instance from
    /// starting, and the previous deploy keeps serving.
    /// </summary>
    public static async Task MigrateRentDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();

        if (!scope.ServiceProvider.GetRequiredService<IConfiguration>().GetValue<bool>(MigrateOnStartupKey))
        {
            return;
        }

        var dbContext = scope.ServiceProvider.GetRequiredService<RentDbContext>();
        var pending = (await dbContext.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        if (pending.Count == 0)
        {
            return;
        }

        scope.ServiceProvider.GetRequiredService<ILoggerFactory>()
            .CreateLogger("Zuno.Rent.Migrations")
            .LogInformation("Applying {Count} Rent migration(s): {Migrations}", pending.Count, string.Join(", ", pending));
        await dbContext.Database.MigrateAsync(cancellationToken);
    }
}
