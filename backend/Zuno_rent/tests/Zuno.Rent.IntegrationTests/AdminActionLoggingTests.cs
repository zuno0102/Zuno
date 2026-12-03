using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Zuno.Rent.Infrastructure.Services;

namespace Zuno.Rent.IntegrationTests;

/// <summary>
/// Every admin change on the Rent server is reported for the admin log, with a readable label, and
/// a change refused to someone not allowed is reported as refused. Reads are not reported.
/// </summary>
public class AdminActionLoggingTests(AdminActionLoggingTests.Factory factory) : IClassFixture<AdminActionLoggingTests.Factory>
{
    /// <summary>The Rent host without the sender, so what is reported stays in the queue to read.</summary>
    public class Factory : RentApiFactory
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

        var created = await client.PostAsJsonAsync("/api/v1/admin/rental-categories", new { name = $"Tents {Guid.NewGuid():N}", maxCancelPercent = 10 });
        created.StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/api/v1/admin/rental-categories")).StatusCode.Should().Be(HttpStatusCode.OK);

        var report = Drain().Should().ContainSingle().Subject;
        report.Action.Should().Be("Added rent category");
        report.Method.Should().Be("POST");
        report.Path.Should().Be("/api/v1/admin/rental-categories");
        report.AdminUserId.Should().Be(admin);
        report.StatusCode.Should().Be(200);

        var id = (await created.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("data").GetProperty("id").GetGuid();
        (await client.PutAsJsonAsync($"/api/v1/admin/rental-categories/{id}", new { name = "Tents renamed", maxCancelPercent = 10, isActive = true }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var edited = Drain().Should().ContainSingle().Subject;
        edited.Action.Should().Be("Edited rent category");
        edited.Target.Should().Be(id.ToString());
    }

    [Fact]
    public async Task A_change_refused_to_a_non_admin_is_reported_as_refused()
    {
        Drain();
        var customer = Guid.NewGuid();

        (await factory.ClientFor(customer, "Customer").PostAsJsonAsync("/api/v1/admin/rental-categories", new { name = "Nope", maxCancelPercent = 10 }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var report = Drain().Should().ContainSingle().Subject;
        report.Action.Should().Be("Refused: Added rent category");
        report.StatusCode.Should().Be(403);
        report.AdminUserId.Should().Be(customer);
    }

    [Fact]
    public async Task Changes_outside_the_admin_endpoints_are_not_reported()
    {
        Drain();

        await factory.ClientFor(Guid.NewGuid(), "Customer").GetAsync("/api/v1/rental-categories");

        Drain().Should().BeEmpty();
    }
}
