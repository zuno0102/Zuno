using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Npgsql;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Common.Services;
using Zuno.Application.Common.Settings;
using Zuno.Infrastructure.BackgroundJobs;
using Zuno.Infrastructure.Persistence;
using Zuno.Infrastructure.Persistence.Interceptors;
using Zuno.Infrastructure.Repositories;
using Zuno.Infrastructure.Resilience;
using Zuno.Infrastructure.Services;
using Zuno.Infrastructure.StoreBilling;

namespace Zuno.Infrastructure;

public static class DependencyInjection
{
    /// <param name="isDevelopment">
    /// Gates the settings that must never be switched on in a deployed environment — currently
    /// simulated payouts, which report wages as sent without moving money.
    /// </param>
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        bool isDevelopment)
    {
        services.AddHttpContextAccessor();

        services.AddSingleton<IDateTimeProvider, DateTimeProvider>();
        services.AddScoped<ICurrentUserService, CurrentUserService>();

        services.AddScoped<AuditableEntitySaveChangesInterceptor>();

        // The connection string is read when the context is first built, not here. Reading it at
        // registration time baked whichever value was present at that instant into the options,
        // and a test host that supplies its own configuration sources later — as
        // WebApplicationFactory does — had no way to be heard. The integration suite therefore ran
        // against the developer's own database while believing it had a throwaway one.
        services.AddDbContext<ZunoDbContext>((serviceProvider, options) =>
        {
            var connectionString = serviceProvider.GetRequiredService<IConfiguration>()
                    .GetConnectionString("ZunoDatabase")
                ?? throw new InvalidOperationException("Connection string 'ZunoDatabase' was not found.");

            // A bounded pool per instance. Npgsql's default (100) equals Postgres's default connection
            // limit, so under load one instance took every connection the server had: the database then
            // ran a hundred queries at once and slowed them all, and a second instance behind a load
            // balancer would have been refused outright. Requests beyond the pool wait their turn instead.
            // An explicit "Maximum Pool Size" in the connection string still wins.
            var builder = new NpgsqlConnectionStringBuilder(connectionString);
            if (!connectionString.Contains("Maximum Pool Size", StringComparison.OrdinalIgnoreCase)
                && !connectionString.Contains("MaxPoolSize", StringComparison.OrdinalIgnoreCase))
            {
                builder.MaxPoolSize = serviceProvider.GetRequiredService<IConfiguration>()
                    .GetValue("Database:MaxPoolSize", 30);
            }

            // Split queries: a read that includes several lists (an order with its crew, answers and
            // proposals) runs as one small query per list instead of one join whose rows multiply. On a
            // million orders the single join took 15 s for one worker's jobs.
            options.UseNpgsql(builder.ConnectionString, npgsql => npgsql.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
                .UseSnakeCaseNamingConvention();
        });

        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<ZunoDbContext>());

        services.AddOptions<JwtSettings>()
            .Bind(configuration.GetSection(JwtSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Uploads on the local disk, or in an S3-compatible bucket that survives deploys. A bucket with
        // a setting missing fails at boot, not at someone's first upload.
        services.AddOptions<FileStorageSettings>()
            .Bind(configuration.GetSection(FileStorageSettings.SectionName))
            .Validate(
                s => s.UsesS3 || string.Equals(s.Provider, FileStorageProviders.Local, StringComparison.OrdinalIgnoreCase),
                $"FileStorage:Provider must be {FileStorageProviders.Local} or {FileStorageProviders.S3}.")
            .Validate(
                s => !s.UsesS3 || s.S3.Missing(needsPrivateBucket: true).Count == 0,
                "FileStorage:Provider S3 needs FileStorage:S3:Bucket, PrivateBucket (a different, private bucket), "
                + "AccessKeyId, SecretAccessKey and PublicBaseUrl.")
            .ValidateOnStart();
        if (configuration.GetSection(FileStorageSettings.SectionName).Get<FileStorageSettings>() is { UsesS3: true } s3Storage)
        {
            services.AddSingleton(_ => Storage.S3Requests.Client(s3Storage.S3));
            services.AddScoped<Storage.IUploadStore, Storage.S3UploadStore>();
            services.AddScoped<IPrivateDocumentStore, Storage.S3PrivateDocumentStore>();
        }
        else
        {
            services.AddScoped<Storage.IUploadStore, Storage.LocalUploadStore>();
            services.AddScoped<IPrivateDocumentStore, LocalPrivateDocumentStore>();
        }

        services.AddOptions<VerificationSettings>()
            .Bind(configuration.GetSection(VerificationSettings.SectionName));

        services.AddOptions<HiringPostCleanupSettings>()
            .Bind(configuration.GetSection(HiringPostCleanupSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddHostedService<UnfilledHiringPostCleanupService>();

        // Business rules the app owner can change, read from the platform_settings table into memory and
        // refreshed in the background, so no request pays a database round trip for them.
        services.AddOptions<PlatformSettingsOptions>()
            .Bind(configuration.GetSection(PlatformSettingsOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<IPlatformSettings, PlatformSettingsStore>();
        services.AddSingleton<IUiConfigStore, UiConfigStore>();
        services.AddHostedService<PlatformSettingsRefreshService>();

        // The code that proves a mobile is the person's own. Off asks for nothing; Test shows the code in
        // the app, for local runs and tests; Firebase has the app get Google's signed proof, which is
        // checked against Google's public keys (no secret is held here). A live server set to Firebase
        // without its project fails at boot, not at sign-up.
        services.AddOptions<PhoneOtpSettings>()
            .Bind(configuration.GetSection(PhoneOtpSettings.SectionName))
            .ValidateDataAnnotations()
            .Validate(
                settings => PhoneOtpModes.All.Contains(settings.Mode),
                $"PhoneOtp:Mode must be one of: {string.Join(", ", PhoneOtpModes.All)}.")
            .Validate(
                settings => settings.Mode != PhoneOtpModes.Firebase || !string.IsNullOrWhiteSpace(settings.FirebaseProjectId),
                "PhoneOtp:Mode Firebase needs PhoneOtp:FirebaseProjectId.")
            .Validate(
                settings => settings.Mode != PhoneOtpModes.Test || isDevelopment,
                "PhoneOtp:Mode Test shows the code in the app, so it is for Development only. Use Off or Firebase.")
            .ValidateOnStart();

        // Fast2Sms was removed in 1.26. A host still set to it runs as Off (no code asked, as before
        // that provider) instead of refusing to start, until its setting is changed to Firebase.
        services.PostConfigure<PhoneOtpSettings>(settings =>
        {
            if (string.Equals(settings.Mode, PhoneOtpModes.RemovedFast2Sms, StringComparison.OrdinalIgnoreCase))
            {
                settings.Mode = PhoneOtpModes.Off;
            }
        });
        services.AddSingleton<IPhoneOtpSender, TestPhoneOtpSender>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddHttpClient(nameof(FirebasePhoneProof), client => client.Timeout = TimeSpan.FromSeconds(10));

        // One instance, so Google's keys are fetched once and kept as long as Google says they last.
        services.AddSingleton<IFirebasePhoneProof>(sp => new FirebasePhoneProof(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(FirebasePhoneProof)),
            sp.GetRequiredService<IOptions<PhoneOtpSettings>>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<FirebasePhoneProof>>()));

        // The Super Admin's second sign-in step. A configured key must be a real 32-byte key: a
        // typo found at boot, not at the moment the owner tries to sign in.
        services.AddOptions<Zuno.Application.Common.Security.SecuritySettings>()
            .Bind(configuration.GetSection(Zuno.Application.Common.Security.SecuritySettings.SectionName))
            .Validate(
                settings => string.IsNullOrWhiteSpace(settings.TwoFactorKey) || IsKey32(settings.TwoFactorKey),
                "Security:TwoFactorKey must be 32 random bytes, base64 (e.g. from: openssl rand -base64 32).")
            .ValidateOnStart();

        services.AddOptions<VacancySettings>()
            .Bind(configuration.GetSection(VacancySettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Razorpay moves the money. Its credentials are validated on start-up, so a deployment
        // missing them fails at boot with a clear message rather than at the moment someone
        // tries to pay their crew.
        services.AddOptions<RazorpaySettings>()
            .Bind(configuration.GetSection(RazorpaySettings.SectionName))
            .ValidateDataAnnotations()
            // Simulated payouts outside Development would mean an app reporting wages as sent
            // while no money moved — the one failure a payment system must never have. Refused
            // at boot rather than discovered by an unpaid worker.
            .Validate(
                settings => !settings.SimulatePayouts || isDevelopment,
                "Razorpay:SimulatePayouts must be false outside Development. Simulated payouts "
                + "report success without moving money.")
            // The same danger from the other end: a run that collects nothing still releases
            // wages, so leaving this on in production would pay a crew the business never paid for.
            .Validate(
                settings => !settings.SimulateCollection || isDevelopment,
                "Razorpay:SimulateCollection must be false outside Development. It skips taking "
                + "the business's money while still paying the crew.")
            .ValidateOnStart();

        services.AddHttpClient<IPayoutProvider, RazorpayPayoutProvider>((sp, client) =>
            {
                var razorpay = sp.GetRequiredService<IOptions<RazorpaySettings>>().Value;
                client.BaseAddress = new Uri(razorpay.BaseUrl);
                client.DefaultRequestHeaders.Authorization =
                    RazorpayPayoutProvider.BuildAuthHeader(razorpay);
                client.Timeout = TimeSpan.FromSeconds(30);
            })
            // A payment API is exactly where a blind retry is dangerous, so only the idempotent
            // calls are protected — every payout carries an idempotency key, which is what makes
            // retrying one safe.
            .AddPolicyHandler(PollyPolicies.GetRetryPolicy())
            .AddPolicyHandler(PollyPolicies.GetCircuitBreakerPolicy());

        services.AddScoped<IBusinessReputationService, BusinessReputationService>();

        // Each business's Rent record, read from the Rent API and folded into its standing on a timer.
        // No retry policy: the time-out is already long enough for a sleeping server to wake, and the
        // next run is the retry.
        services.AddOptions<RentApiSettings>()
            .Bind(configuration.GetSection(RentApiSettings.SectionName))
            .ValidateDataAnnotations()
            .Validate(
                s => !s.IsConfigured || Uri.TryCreate(s.BaseUrl, UriKind.Absolute, out _),
                "RentApi:BaseUrl must be an absolute URL, or empty to switch the Rent figures off.")
            .ValidateOnStart();
        services.AddHttpClient<IRentReputationClient, RentReputationClient>((sp, client) =>
        {
            var rentApi = sp.GetRequiredService<IOptions<RentApiSettings>>().Value;
            if (rentApi.IsConfigured)
            {
                client.BaseAddress = new Uri(rentApi.BaseUrl.TrimEnd('/') + "/");
            }

            client.Timeout = TimeSpan.FromSeconds(rentApi.TimeoutSeconds);
        });
        services.AddOptions<ReputationSyncSettings>()
            .Bind(configuration.GetSection(ReputationSyncSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddScoped<IBusinessReputationSync, BusinessReputationSync>();
        services.AddHostedService<ReputationSyncService>();

        // The listings a business has in Rent and Marketplace, for the plan over all three areas.
        // Keyed calls between the APIs; the key is never sent to an app.
        services.AddOptions<MarketplaceApiSettings>()
            .Bind(configuration.GetSection(MarketplaceApiSettings.SectionName))
            .ValidateDataAnnotations()
            .Validate(
                s => !s.IsConfigured || Uri.TryCreate(s.BaseUrl, UriKind.Absolute, out _),
                "MarketplaceApi:BaseUrl must be an absolute URL, or empty to leave Marketplace out.")
            .ValidateOnStart();
        services.Configure<InternalApiSettings>(configuration.GetSection(InternalApiSettings.SectionName));
        services.AddHttpClient(AreaListingsClient.RentClient, (sp, client) =>
        {
            var api = sp.GetRequiredService<IOptions<RentApiSettings>>().Value;
            if (api.IsConfigured)
            {
                client.BaseAddress = new Uri(api.BaseUrl.TrimEnd('/') + "/");
            }

            client.Timeout = TimeSpan.FromSeconds(api.TimeoutSeconds);
        });
        services.AddHttpClient(AreaListingsClient.MarketplaceClient, (sp, client) =>
        {
            var api = sp.GetRequiredService<IOptions<MarketplaceApiSettings>>().Value;
            if (api.IsConfigured)
            {
                client.BaseAddress = new Uri(api.BaseUrl.TrimEnd('/') + "/");
            }

            client.Timeout = TimeSpan.FromSeconds(api.TimeoutSeconds);
        });
        services.AddScoped<IAreaListings, AreaListingsClient>();
        services.AddHostedService<PlanExpiryService>();

        // Reminds the Super Admins before the domain, servers and other paid services fall due.
        services.AddHostedService<RenewalReminderService>();

        // In-app purchases of plans and fees (Google Play, App Store). Each store is off until its
        // settings exist; the website keeps Razorpay either way.
        services.AddOptions<StoreBillingSettings>().Bind(configuration.GetSection(StoreBillingSettings.SectionName));
        services.TryAddSingleton(TimeProvider.System);
        services.AddHttpClient(nameof(GooglePlayReceipts), client => client.Timeout = TimeSpan.FromSeconds(20));
        services.AddSingleton<IGooglePlayReceipts>(sp => new GooglePlayReceipts(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(GooglePlayReceipts)),
            sp.GetRequiredService<IOptions<StoreBillingSettings>>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<GooglePlayReceipts>>()));
        services.AddSingleton<IAppStoreReceipts>(sp => new AppStoreReceipts(
            sp.GetRequiredService<IOptions<StoreBillingSettings>>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<AppStoreReceipts>>(),
            AppleRootCertificate.Load()));
        services.AddHostedService<GooglePlayRefundService>();
        services.AddScoped<IBusinessTrustService, BusinessTrustService>();
        services.AddScoped<IBookingWageService, BookingWageService>();
        services.AddScoped<IWorkerEarningsService, WorkerEarningsService>();
        // OpenStreetMap requires a real User-Agent identifying the client, and blocks requests
        // without one. This is also why place search is proxied through us rather than called from
        // the app: one identifiable caller, one cache, and a key can be added here later.
        services.AddMemoryCache();
        services.AddSingleton<IReadCache, MemoryReadCache>();
        services.AddHttpClient<IPlaceSearchService, NominatimPlaceSearchService>(client =>
            {
                client.BaseAddress = new Uri("https://nominatim.openstreetmap.org");
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Zuno/1.0 (hiring app; contact: support@zuno.local)");
                client.Timeout = TimeSpan.FromSeconds(10);
            })
            .AddPolicyHandler(PollyPolicies.GetRetryPolicy());
        // Routing, on the same free OpenStreetMap footing as the place search. The public demo host
        // is for development only; swapping it for a self-hosted OSRM is a change to this URL alone.
        services.AddHttpClient<IRouteService, OsrmRouteService>(client =>
            {
                client.BaseAddress = new Uri("https://router.project-osrm.org");
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Zuno/1.0 (hiring app; contact: support@zuno.local)");
                client.Timeout = TimeSpan.FromSeconds(12);
            })
            .AddPolicyHandler(PollyPolicies.GetRetryPolicy());



        services.AddScoped<IPasswordHasher, PasswordHasher>();
        services.AddScoped<IJwtTokenService, JwtTokenService>();
        // Email: logged only until an SMTP provider is set (Email:Provider = Smtp, with its host,
        // login and from-address). A live server set to Smtp without them fails at boot, not at the
        // moment somebody needs their password reset.
        services.AddOptions<EmailSettings>()
            .Bind(configuration.GetSection(EmailSettings.SectionName))
            .ValidateDataAnnotations()
            .Validate(
                settings => EmailProviders.All.Contains(settings.Provider),
                $"Email:Provider must be one of: {string.Join(", ", EmailProviders.All)}.")
            .Validate(
                settings => settings.Provider != EmailProviders.Smtp
                    || (!string.IsNullOrWhiteSpace(settings.Host) && !string.IsNullOrWhiteSpace(settings.FromAddress)),
                "Email:Provider Smtp needs Email:Host and Email:FromAddress.")
            .ValidateOnStart();
        if (configuration[$"{EmailSettings.SectionName}:{nameof(EmailSettings.Provider)}"] == EmailProviders.Smtp)
        {
            services.AddSingleton<IMailTransport, SmtpMailTransport>();
            services.AddScoped<IEmailService, SmtpEmailService>();
        }
        else
        {
            services.AddScoped<IEmailService, EmailService>();
        }
        services.AddScoped<IFileStorageService, FileStorageService>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IBusinessOwnerProfileRepository, BusinessOwnerProfileRepository>();
        services.AddScoped<IBusinessServiceRepository, BusinessServiceRepository>();
        services.AddScoped<IBusinessWorkerRepository, BusinessWorkerRepository>();
        services.AddScoped<IBookingRepository, BookingRepository>();

        // Scaffolded for Phase 2+ external callers (FCM, SMS/email gateways) — see PollyPolicies.
        services.AddHttpClient("Resilient")
            .AddPolicyHandler(PollyPolicies.GetRetryPolicy())
            .AddPolicyHandler(PollyPolicies.GetCircuitBreakerPolicy());

        return services;
    }

    private static bool IsKey32(string base64)
    {
        try
        {
            return Convert.FromBase64String(base64).Length == 32;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
