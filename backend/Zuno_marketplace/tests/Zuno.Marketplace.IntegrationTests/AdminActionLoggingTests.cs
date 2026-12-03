using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Zuno.Marketplace.Infrastructure.Services;

namespace Zuno.Marketplace.IntegrationTests;

/// <summary>
/// Every admin change on the Marketplace server is reported for the admin log, with a readable
/// label, and a change refused to someone not allowed is reported as refused. Reads are not reported.
/// </summary>
public class AdminActionLoggingTests(AdminActionLoggingTests.Factory factory) : IClassFixture<AdminActionLoggingTests.Factory>
{
    /// <summary>The Marketplace host without the sender, so what is reported stays in the queue to read.</summary>
    public class Factory : MarketplaceApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureTestServices(services =>
            {
                var sender = services.Single(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(AdminActionSender));
                services.Remove(sender);
            });
        }
    }

    private List<AdminActionReport> Drain()
    {
        var reader = factory.Services.GetRequiredService<AdminActionReporter>().Reader;
        var reports = new List<AdminActionReport>();
        while (reader.TryRead(out var report))
        {
            reports.Add(report);
        }

        return reports;
    }

    [Fact]
    public async Task A_Super_Admin_change_is_reported_with_its_label_and_a_read_is_not()
    {
        Drain();
        var admin = Guid.NewGuid();
        var client = factory.ClientFor(admin, "SuperAdmin");

        var created = await client.PostAsJsonAsync("/api/v1/admin/marketplace/categories", new { name = $"Mobiles {Guid.NewGuid():N}", kind = "Listing", displayOrder = 7 });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        (await client.GetAsync("/api/v1/admin/marketplace/categories")).StatusCode.Should().Be(HttpStatusCode.OK);

        var report = Drain().Should().ContainSingle().Subject;
        report.Action.Should().Be("Added marketplace category");
        report.Method.Should().Be("POST");
        report.AdminUserId.Should().Be(admin);
        report.StatusCode.Should().Be(201);

        var id = (await created.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("data").GetProperty("id").GetString();
        (await client.PostAsJsonAsync($"/api/v1/admin/marketplace/categories/{id}/fields", new { label = "Brand", fieldType = "Text", isRequired = true }))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        var field = Drain().Should().ContainSingle().Subject;
        field.Action.Should().Be("Added marketplace field");
        field.Target.Should().Be(id);
    }

    [Fact]
    public async Task A_change_refused_to_a_business_is_reported_as_refused()
    {
        Drain();
        var business = Guid.NewGuid();

        (await factory.ClientFor(business).PostAsJsonAsync("/api/v1/admin/marketplace/categories", new { name = "Nope", kind = "Listing", displayOrder = 1 }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var report = Drain().Should().ContainSingle().Subject;
        report.Action.Should().Be("Refused: Added marketplace category");
        report.StatusCode.Should().Be(403);
        report.AdminUserId.Should().Be(business);
    }
}
