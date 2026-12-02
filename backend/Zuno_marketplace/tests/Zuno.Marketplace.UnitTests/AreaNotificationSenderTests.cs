using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Zuno.Marketplace.Application.Common;
using Zuno.Marketplace.Infrastructure.Services;

namespace Zuno.Marketplace.UnitTests;

/// <summary>
/// Handing Marketplace news to the Service API's bell: one call with the shared key, nothing at all when the
/// address or key is missing, and no retrying a notice the Service API refused.
/// </summary>
public class AreaNotificationSenderTests
{
    private static readonly AreaNotice Notice = new(
        [Guid.NewGuid()], "RentalBooked", "New rent booking", "Priya booked 50 × Chair for 6–7 Dec.", "RentalOrder", Guid.NewGuid());

    private static AreaNotificationSender Sender(Handler handler, string baseUrl = "https://service.test", string key = "the-key") => new(
        new QueuedAreaNotifier(NullLogger<QueuedAreaNotifier>.Instance),
        new Factory(handler),
        Options.Create(new ServiceNotificationSettings { BaseUrl = baseUrl, Key = key }),
        NullLogger<AreaNotificationSender>.Instance);

    [Fact]
    public async Task Posts_the_notice_to_the_internal_endpoint_with_the_shared_key()
    {
        var handler = new Handler(HttpStatusCode.NoContent);

        (await Sender(handler).SendAsync(Notice, default)).Should().BeTrue();

        var request = handler.Requests.Should().ContainSingle().Subject;
        request.Uri.Should().Be("https://service.test/api/v1/internal/notifications");
        request.Key.Should().Be("the-key");
        using var body = JsonDocument.Parse(request.Body);
        body.RootElement.GetProperty("kind").GetString().Should().Be("RentalBooked");
        body.RootElement.GetProperty("target").GetString().Should().Be("RentalOrder");
        body.RootElement.GetProperty("targetId").GetGuid().Should().Be(Notice.TargetId);
        body.RootElement.GetProperty("userIds")[0].GetGuid().Should().Be(Notice.UserIds[0]);
    }

    [Theory]
    [InlineData("", "the-key")]
    [InlineData("https://service.test", "")]
    public async Task Without_an_address_or_key_nothing_is_sent(string baseUrl, string key)
    {
        var handler = new Handler(HttpStatusCode.NoContent);

        (await Sender(handler, baseUrl, key).SendAsync(Notice, default)).Should().BeFalse();

        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task A_refused_notice_is_not_tried_again()
    {
        var handler = new Handler(HttpStatusCode.NotFound);

        (await Sender(handler).SendAsync(Notice, default)).Should().BeFalse();

        handler.Requests.Should().ContainSingle("a wrong key or a bad notice will not change on a retry");
    }

    [Fact]
    public void Queuing_a_notice_never_throws_and_never_waits()
    {
        var queue = new QueuedAreaNotifier(NullLogger<QueuedAreaNotifier>.Instance);

        for (var i = 0; i < 1500; i++)
        {
            queue.Notify(Notice);
        }

        queue.Reader.TryRead(out var first).Should().BeTrue("the oldest give way when the queue is full, the newest stay");
        first.Should().Be(Notice);
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class Handler(HttpStatusCode status) : HttpMessageHandler
    {
        public List<(string Uri, string? Key, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((
                request.RequestUri!.ToString(),
                request.Headers.TryGetValues("X-Zuno-Internal-Key", out var keys) ? keys.Single() : null,
                await request.Content!.ReadAsStringAsync(cancellationToken)));
            return new HttpResponseMessage(status);
        }
    }
}
