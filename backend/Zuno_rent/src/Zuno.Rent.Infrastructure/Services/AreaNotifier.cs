using System.Net.Http.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Zuno.Rent.Application.Common;

namespace Zuno.Rent.Infrastructure.Services;

/// <summary>Where the bell is: the Service API's address and the key the APIs share.</summary>
public class ServiceNotificationSettings
{
    public string BaseUrl { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(BaseUrl) && !string.IsNullOrWhiteSpace(Key);
}

/// <summary>
/// Takes a notice and returns at once: it goes on a queue that <see cref="AreaNotificationSender"/>
/// empties in the background, so the customer's booking never waits on the Service API.
/// </summary>
public sealed class QueuedAreaNotifier(ILogger<QueuedAreaNotifier> logger) : IAreaNotifier
{
    // Bounded: if the Service API is down for long, the oldest notices give way rather than memory.
    private readonly Channel<AreaNotice> _queue = Channel.CreateBounded<AreaNotice>(
        new BoundedChannelOptions(1000) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    public ChannelReader<AreaNotice> Reader => _queue.Reader;

    public void Notify(AreaNotice notice)
    {
        if (notice.UserIds.Count == 0 || !_queue.Writer.TryWrite(notice))
        {
            logger.LogWarning("A {Kind} notice could not be queued.", notice.Kind);
        }
    }
}

/// <summary>
/// Posts queued notices to the Service API's internal notifications endpoint. A sleeping Service API
/// is waited for and tried again a couple of times; a notice that still cannot go is logged and
/// dropped, never retried for ever, and never surfaces to anyone as an error.
/// </summary>
public sealed class AreaNotificationSender(
    QueuedAreaNotifier queue,
    IHttpClientFactory httpClients,
    IOptions<ServiceNotificationSettings> settings,
    ILogger<AreaNotificationSender> logger) : BackgroundService
{
    public const string ClientName = "service-notifications";

    private const string HeaderName = "X-Zuno-Internal-Key";

    private static readonly TimeSpan[] Waits = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(20)];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var notice in queue.Reader.ReadAllAsync(stoppingToken))
        {
            await SendAsync(notice, stoppingToken);
        }
    }

    /// <summary>One notice, with a couple of tries. Public so tests can send without the loop.</summary>
    public async Task<bool> SendAsync(AreaNotice notice, CancellationToken cancellationToken)
    {
        var options = settings.Value;
        if (!options.IsConfigured)
        {
            return false;
        }

        for (var attempt = 0; ; attempt++)
        {
            try
            {
                using var request = new HttpRequestMessage(
                    HttpMethod.Post, new Uri(new Uri(options.BaseUrl.TrimEnd('/') + "/"), "api/v1/internal/notifications"))
                {
                    Content = JsonContent.Create(new
                    {
                        userIds = notice.UserIds,
                        kind = notice.Kind,
                        title = notice.Title,
                        body = notice.Body,
                        target = notice.Target,
                        targetId = notice.TargetId,
                    }),
                };
                request.Headers.Add(HeaderName, options.Key);

                using var response = await httpClients.CreateClient(ClientName).SendAsync(request, cancellationToken);
                if (response.IsSuccessStatusCode)
                {
                    return true;
                }

                logger.LogWarning("The Service API refused a {Kind} notice: {Status}.", notice.Kind, (int)response.StatusCode);

                // A refusal of the notice itself will not change on a retry.
                if ((int)response.StatusCode is >= 400 and < 500)
                {
                    return false;
                }
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning("The Service API could not be reached for a {Kind} notice ({Error}).", notice.Kind, exception.GetType().Name);
            }

            if (attempt >= Waits.Length)
            {
                return false;
            }

            await Task.Delay(Waits[attempt], cancellationToken);
        }
    }
}
