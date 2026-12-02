using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Zuno.Application.Common.Settings;
using Zuno.Domain.Enums;
using Zuno.Infrastructure.Persistence;

namespace Zuno.Api.IntegrationTests;

/// <summary>
/// The door the Rent and Marketplace APIs knock on to reach the bell: shut (404) without the shared
/// key, open with it, and what comes in lands in the notifications table like any other.
/// </summary>
public class InternalNotificationsEndpointTests(ZunoApiFactory factory) : IClassFixture<ZunoApiFactory>
{
    private const string Url = "/api/v1/internal/notifications";

    private readonly HttpClient _client = factory.CreateClient();

    private string Key => factory.Services.GetRequiredService<IOptions<InternalApiSettings>>().Value.Key;

    private static object Notice(Guid userId, Guid orderId) => new
    {
        userIds = new[] { userId },
        kind = "RentalBooked",
        title = "New rent booking",
        body = "Priya booked 50 × Chair for 6–7 Dec.",
        target = "RentalOrder",
        targetId = orderId,
    };

    private Task<HttpResponseMessage> PostAsync(object body, string? key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Url) { Content = JsonContent.Create(body) };
        if (key is not null)
        {
            request.Headers.Add(InternalApiSettings.HeaderName, key);
        }

        return _client.SendAsync(request);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-the-key")]
    public async Task Without_the_shared_key_the_endpoint_does_not_exist(string? key)
    {
        var response = await PostAsync(Notice(Guid.NewGuid(), Guid.NewGuid()), key);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task With_the_key_the_notice_is_stored_for_the_bell()
    {
        Key.Should().NotBeNullOrWhiteSpace("the test host runs with the development key");

        // A real account: a notification belongs to a user who exists.
        var registered = await _client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email = $"{Guid.NewGuid():N}@example.com",
            phoneNumber = TestPhone.Next(),
            password = "Str0ng!Pass",
            firstName = "Rent",
            lastName = "Owner",
            role = "BusinessOwner",
        });
        registered.StatusCode.Should().Be(HttpStatusCode.OK);
        var userId = (await registered.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>())
            .GetProperty("data").GetProperty("user").GetProperty("id").GetGuid();
        var orderId = Guid.NewGuid();

        var response = await PostAsync(Notice(userId, orderId), Key);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ZunoDbContext>();
        var row = await db.Notifications.AsNoTracking().SingleAsync(n => n.UserId == userId);
        row.Kind.Should().Be(NotificationKind.RentalBooked);
        row.Target.Should().Be(NotificationTarget.RentalOrder);
        row.TargetId.Should().Be(orderId);
        row.Title.Should().Be("New rent booking");
    }

    [Fact]
    public async Task A_service_kind_is_refused_even_with_the_key()
    {
        var response = await PostAsync(new
        {
            userIds = new[] { Guid.NewGuid() },
            kind = "BookingConfirmed",
            title = "Booking confirmed",
            body = "Not from Rent.",
            target = "Booking",
            targetId = Guid.NewGuid(),
        }, Key);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
