using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Modules.AdminConsole;

namespace Zuno.Infrastructure.BackgroundJobs;

/// <summary>
/// Every hour: sends the renewal reminders that are due today. Each reminder goes out once (the item
/// remembers it), so running hourly costs nothing and a server that slept catches up when it wakes.
/// </summary>
public class RenewalReminderService(IServiceScopeFactory scopeFactory, ILogger<RenewalReminderService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var reminders = scope.ServiceProvider.GetRequiredService<RenewalReminders>();
                var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
                await reminders.RunAsync(IndiaTime.Today(clock.UtcNow), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Shutting down; the next start catches up.
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Sending renewal reminders failed; retried next hour.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
