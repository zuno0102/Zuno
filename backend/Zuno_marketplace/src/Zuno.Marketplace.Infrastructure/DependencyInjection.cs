using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Zuno.Marketplace.Application.Common;
using Zuno.Marketplace.Infrastructure.Persistence;
using Zuno.Marketplace.Infrastructure.Services;

namespace Zuno.Marketplace.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "MarketplaceDatabase";

    public const string MigrateOnStartupKey = "Database:MigrateOnStartup";

    public static IServiceCollection AddMarketplaceInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<AuditInterceptor>();

        services.AddOptions<MarketplaceSettings>()
            .Bind(configuration.GetSection(MarketplaceSettings.SectionName))
            .ValidateDataAnnotations()
            .Validate(s => s.DefaultPageSize <= s.MaxPageSize, "Marketplace:DefaultPageSize must not exceed MaxPageSize.")
            .ValidateOnStart();
        // Uploads on the local disk, or in an S3-compatible bucket that survives deploys. A bucket with
        // a setting missing fails at boot, not at someone's first upload.
        services.AddOptions<MarketplaceFileStorageSettings>()
            .Bind(configuration.GetSection(MarketplaceFileStorageSettings.SectionName))
            .Validate(
                s => s.UsesS3 || string.Equals(s.Provider, Storage.FileStorageProviders.Local, StringComparison.OrdinalIgnoreCase),
                $"FileStorage:Provider must be {Storage.FileStorageProviders.Local} or {Storage.FileStorageProviders.S3}.")
            .Validate(
                s => !s.UsesS3 || s.S3.Missing().Count == 0,
                "FileStorage:Provider S3 needs FileStorage:S3:Bucket, AccessKeyId, SecretAccessKey and PublicBaseUrl.")
            .ValidateOnStart();
        if (configuration.GetSection(MarketplaceFileStorageSettings.SectionName).Get<MarketplaceFileStorageSettings>() is { UsesS3: true } s3Storage)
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

        // Names and verification come from the Service API, asked with the caller's own login.
        services.AddHttpClient<IServiceDirectory, ServiceDirectory>();

        // The plan over all three areas lives in the Service API; it is asked before a listing goes live.
        services.AddHttpClient<IServicePlanGate, ServicePlanGate>();

        // Online pay for orders. Simulated collection takes no money, so it is refused outside Development.
        services.AddOptions<MarketplacePaymentSettings>()
            .Bind(configuration.GetSection(MarketplacePaymentSettings.SectionName))
            .Validate<IHostEnvironment>(
                (settings, environment) => !settings.SimulateCollection || environment.IsDevelopment(),
                "MarketplacePayments:SimulateCollection must be false outside Development: it marks payments as made without taking money.")
            .ValidateOnStart();

        // One merchant account for the whole platform: without keys of its own, Marketplace takes
        // payments with the Service API's Razorpay keys, as Rent does.
        services.PostConfigure<MarketplacePaymentSettings>(settings =>
        {
            if (string.IsNullOrWhiteSpace(settings.KeyId) && string.IsNullOrWhiteSpace(settings.KeySecret))
            {
                settings.KeyId = configuration["Razorpay:KeyId"] ?? string.Empty;
                settings.KeySecret = configuration["Razorpay:KeySecret"] ?? string.Empty;
            }
        });
        services.AddHttpClient<IMarketplacePaymentGateway, RazorpayMarketplaceGateway>((sp, client) =>
        {
            client.BaseAddress = new Uri(sp.GetRequiredService<IOptions<MarketplacePaymentSettings>>().Value.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(15);
        });

        // Lets go of unpaid online orders, closes delivered ones after their review days, retries refunds.
        services.AddHostedService<MarketplaceOrderJobService>();

        // Marketplace news reaches Zuno's one bell in the Service API, through the key the APIs share.
        // Queued and sent in the background; with no address or key it is skipped quietly.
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

        // Read when the context is first built, not here, so a test host's own connection string is
        // the one used.
        services.AddDbContext<MarketplaceDbContext>((serviceProvider, options) =>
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

            // Split queries: a post's photos load as one small query instead of a join whose rows multiply.
            options.UseNpgsql(builder.ConnectionString, npgsql => npgsql.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(serviceProvider.GetRequiredService<AuditInterceptor>());
        });

        services.AddScoped<IMarketplaceDbContext>(sp => sp.GetRequiredService<MarketplaceDbContext>());
        services.AddScoped<IMarketplaceMediaStorage, MarketplaceMediaStorage>();

        return services;
    }

    /// <summary>
    /// Brings the Marketplace database up to date before the API takes traffic. Switched by
    /// <c>Database:MigrateOnStartup</c>. Not caught: a failed migration stops the new instance from
    /// starting, and the previous deploy keeps serving.
    /// </summary>
    public static async Task MigrateMarketplaceDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();

        if (!scope.ServiceProvider.GetRequiredService<IConfiguration>().GetValue<bool>(MigrateOnStartupKey))
        {
            return;
        }

        var dbContext = scope.ServiceProvider.GetRequiredService<MarketplaceDbContext>();
        var pending = (await dbContext.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        if (pending.Count == 0)
        {
            return;
        }

        scope.ServiceProvider.GetRequiredService<ILoggerFactory>()
            .CreateLogger("Zuno.Marketplace.Migrations")
            .LogInformation("Applying {Count} Marketplace migration(s): {Migrations}", pending.Count, string.Join(", ", pending));
        await dbContext.Database.MigrateAsync(cancellationToken);
    }
}
