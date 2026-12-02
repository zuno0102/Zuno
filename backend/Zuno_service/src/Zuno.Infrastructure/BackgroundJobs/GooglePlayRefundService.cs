using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Zuno.Application.Common.Settings;
using Zuno.Application.Modules.BusinessPlans;

namespace Zuno.Infrastructure.BackgroundJobs;

/// <summary>
/// Once a day: asks Google Play which purchases it refunded or cancelled in the last 30 days and takes
/// back what they bought. Off while Google Play billing is not set up. Each run reads the whole 30
/// days, so a run missed while the API slept is caught up by the next one.
/// </summary>
public class GooglePlayRefundService(
    IServiceScopeFactory scopeFactory,
    IOptions<StoreBillingSettings> settings,
    ILogger<GooglePlayRefundService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.Value.GooglePlay.IsConfigured)
        {
            return;
        }

        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<ISender>().Send(new CheckGooglePlayRefundsCommand(), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Shutting down; the next start catches up.
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Checking Google Play refunds failed; retried tomorrow.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
