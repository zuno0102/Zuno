using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Zuno.Marketplace.Infrastructure.Services;

namespace Zuno.Marketplace.UnitTests;

/// <summary>
/// Admin changes made on the Marketplace server go to the one admin log in the Service API: one call with
/// the shared key and the area "Marketplace", nothing when the address or key is missing, never a throw.
/// </summary>
public class AdminActionSenderTests
{
    private static readonly AdminActionReport Report = new(
        Guid.NewGuid(), "admin@zuno.test", "PUT", "/api/v1/admin/marketplace/categories/7", "Edited marketplace category", "7", 200, "10.0.0.1");

    private static AdminActionSender Sender(HttpMessageHandler handler, string baseUrl = "https://service.test", string key = "the-key") => new(
        new AdminActionReporter(NullLogger<AdminActionReporter>.Instance),
        new Factory(handler),
        Options.Create(new ServiceNotificationSettings { BaseUrl = baseUrl, Key = key }),
        NullLogger<AdminActionSender>.Instance);

    [Fact]
    public async Task Posts_the_action_to_the_internal_log_with_the_shared_key()
    {
        var handler = new Handler(HttpStatusCode.NoContent);

        (await Sender(handler).SendAsync(Report, default)).Should().BeTrue();

        var request = handler.Requests.Should().ContainSingle().Subject;
        request.Uri.Should().Be("https://service.test/api/v1/internal/admin-actions");
        request.Key.Should().Be("the-key");
        using var body = JsonDocument.Parse(request.Body);
        body.RootElement.GetProperty("area").GetString().Should().Be("Marketplace");
        body.RootElement.GetProperty("action").GetString().Should().Be("Edited marketplace category");
        body.RootElement.GetProperty("adminUserId").GetGuid().Should().Be(Report.AdminUserId!.Value);
        body.RootElement.GetProperty("statusCode").GetInt32().Should().Be(200);
        body.RootElement.GetProperty("target").GetString().Should().Be("7");
    }

    [Theory]
    [InlineData("", "the-key")]
    [InlineData("https://service.test", "")]
    public async Task Without_an_address_or_key_nothing_is_sent(string baseUrl, string key)
    {
        var handler = new Handler(HttpStatusCode.NoContent);

        (await Sender(handler, baseUrl, key).SendAsync(Report, default)).Should().BeFalse();

        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task A_refused_or_unreachable_log_is_a_warning_not_a_failure()
    {
        (await Sender(new Handler(HttpStatusCode.NotFound)).SendAsync(Report, default)).Should().BeFalse();
        (await Sender(new Unreachable()).SendAsync(Report, default)).Should().BeFalse();
    }

    [Fact]
    public void Reporting_never_throws_and_never_waits()
    {
        var queue = new AdminActionReporter(NullLogger<AdminActionReporter>.Instance);

        for (var i = 0; i < 800; i++)
        {
            queue.Report(Report with { Target = i.ToString() });
        }

        queue.Reader.TryRead(out var first).Should().BeTrue();
        first!.Target.Should().Be("300", "the oldest give way when the queue of 500 is full");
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

    private sealed class Unreachable : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("No such host.");
    }
}
