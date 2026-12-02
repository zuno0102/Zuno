using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Zuno.Rent.Application.Common;

namespace Zuno.Rent.Infrastructure.Services;

/// <summary>
/// Asks the Service API, with the key the APIs share, whether two people blocked each other. Any
/// failure answers "not blocked" and is logged: the conversation carries on rather than breaking.
/// </summary>
public sealed class ServiceMessageBlocks(
    IHttpClientFactory httpClients,
    IOptions<ServiceNotificationSettings> settings,
    ILogger<ServiceMessageBlocks> logger) : IMessageBlocks
{
    public const string ClientName = "service-blocks";

    private const string HeaderName = "X-Zuno-Internal-Key";

    public async Task<bool> BlockedEitherWayAsync(Guid firstUserId, Guid secondUserId, CancellationToken cancellationToken)
    {
        var options = settings.Value;
        if (!options.IsConfigured || firstUserId == Guid.Empty || secondUserId == Guid.Empty)
        {
            return false;
        }

        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                new Uri(new Uri(options.BaseUrl.TrimEnd('/') + "/"), $"api/v1/internal/blocks/check?a={firstUserId}&b={secondUserId}"));
            request.Headers.Add(HeaderName, options.Key);

            using var response = await httpClients.CreateClient(ClientName).SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("The block check answered {Status}; the message is allowed.", (int)response.StatusCode);
                return false;
            }

            var body = await response.Content.ReadFromJsonAsync<Envelope>(cancellationToken);
            return body?.Data?.Blocked ?? false;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            logger.LogWarning(exception, "The block check could not reach the Service API; the message is allowed.");
            return false;
        }
    }

    private sealed record Envelope(BlockCheck? Data);

    private sealed record BlockCheck(bool Blocked);
}
