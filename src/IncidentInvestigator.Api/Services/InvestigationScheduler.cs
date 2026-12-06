using System.Collections.Concurrent;
using System.Threading.Channels;
using IncidentInvestigator.Application.Abstractions;
using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Investigations;

using IncidentInvestigator.Api.Configurations;

namespace IncidentInvestigator.Api.Services;

/// <summary>Runs investigations in the background and supports cooperative cancellation.</summary>
public sealed class InvestigationScheduler(IServiceScopeFactory scopes, Microsoft.Extensions.Options.IOptions<SchedulerOptions> options,
    ILogger<InvestigationScheduler> logger) : BackgroundService, IInvestigationScheduler
{
    private readonly Channel<InvestigationId> _queue = Channel.CreateUnbounded<InvestigationId>();
    private readonly ConcurrentDictionary<InvestigationId, CancellationTokenSource> _running = new();

    public void Enqueue(InvestigationId id) => _queue.Writer.TryWrite(id);

    public bool RequestCancel(InvestigationId id)
    {
        if (!_running.TryGetValue(id, out var cts)) return false;
        try { cts.Cancel(); return true; } catch (ObjectDisposedException) { return false; }
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(Enumerable.Range(0, Math.Max(1, options.Value.Workers)).Select(_ => Task.Run(() => WorkerAsync(stoppingToken), stoppingToken)));

    private async Task WorkerAsync(CancellationToken stopping)
    {
        try
        {
            await foreach (var id in _queue.Reader.ReadAllAsync(stopping))
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(stopping);
                _running[id] = cts;
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<IInvestigationOrchestrator>().RunAsync(id, cts.Token);
                }
                catch (Exception ex) { logger.LogError(ex, "Investigation {Id} crashed", id); }
                finally { _running.TryRemove(id, out _); }
            }
        }
        catch (OperationCanceledException) { /* shutting down */ }
    }
}

public sealed class RetentionWorker(IServiceScopeFactory scopes, Microsoft.Extensions.Options.IOptions<RetentionOptions> options, ILogger<RetentionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var o = options.Value;
        if (o.RetentionDays <= 0) return;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, o.SweepIntervalMinutes)));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var purged = await scope.ServiceProvider.GetRequiredService<IInvestigatorUnitOfWork>().Investigations.PurgeAsync(TimeSpan.FromDays(o.RetentionDays), ct);
                if (purged > 0) logger.LogInformation("Retention removed {Count} investigations older than {Days} days", purged, o.RetentionDays);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { logger.LogError(ex, "Retention sweep failed"); }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}
