using System.Net.Http.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Zuno.Marketplace.Infrastructure.Services;

/// <summary>One admin change made on this server, for the admin action log kept by the Service API.</summary>
public record AdminActionReport(
    Guid? AdminUserId,
    string? AdminEmail,
    string Method,
    string Path,
    string Action,
    string? Target,
    int StatusCode,
    string? Ip);

/// <summary>
/// Queues admin actions to be sent in the background, so an admin's request never waits for, or
/// fails because of, the log.
/// </summary>
public sealed class AdminActionReporter(ILogger<AdminActionReporter> logger)
{
    private readonly Channel<AdminActionReport> _queue = Channel.CreateBounded<AdminActionReport>(
        new BoundedChannelOptions(500) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    public ChannelReader<AdminActionReport> Reader => _queue.Reader;

    public void Report(AdminActionReport report)
    {
        if (!_queue.Writer.TryWrite(report))
        {
            logger.LogWarning("An admin action ({Action}) could not be queued for the log.", report.Action);
        }
    }
}

/// <summary>Sends queued admin actions to the Service API's internal log endpoint, with the shared key.</summary>
public sealed class AdminActionSender(
    AdminActionReporter queue,
    IHttpClientFactory httpClients,
    IOptions<ServiceNotificationSettings> settings,
    ILogger<AdminActionSender> logger) : BackgroundService
{
    private const string Area = "Marketplace";
    private const string HeaderName = "X-Zuno-Internal-Key";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var report in queue.Reader.ReadAllAsync(stoppingToken))
        {
            await SendAsync(report, stoppingToken);
        }
    }

    public async Task<bool> SendAsync(AdminActionReport report, CancellationToken cancellationToken)
    {
        var options = settings.Value;
        if (!options.IsConfigured)
        {
            return false;
        }

        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post, new Uri(new Uri(options.BaseUrl.TrimEnd('/') + "/"), "api/v1/internal/admin-actions"))
            {
                Content = JsonContent.Create(new
                {
                    adminUserId = report.AdminUserId,
                    adminEmail = report.AdminEmail,
                    area = Area,
                    method = report.Method,
                    path = report.Path,
                    action = report.Action,
                    target = report.Target,
                    statusCode = report.StatusCode,
                    ip = report.Ip,
                }),
            };
            request.Headers.Add(HeaderName, options.Key);
            using var response = await httpClients.CreateClient(AreaNotificationSender.ClientName).SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("The Service API refused an admin action for the log: {Status}.", (int)response.StatusCode);
            }

            return response.IsSuccessStatusCode;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("The Service API could not be reached for the admin action log ({Error}).", exception.GetType().Name);
            return false;
        }
    }
}
