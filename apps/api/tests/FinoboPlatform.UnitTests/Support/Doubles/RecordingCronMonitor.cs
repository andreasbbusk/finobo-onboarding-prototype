using System.Collections.Concurrent;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.Core.Telemetry.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>The cron-monitor port, running each run and keeping its slug, schedule and outcome, or counting it stopped.</summary>
internal sealed class RecordingCronMonitor : ICronMonitor
{
    private readonly ConcurrentQueue<(string Slug, CronSchedule Schedule, bool Succeeded)> _runs = new();

    private int _stopped;

    /// <summary>Every finished run, in order.</summary>
    internal IReadOnlyCollection<(string Slug, CronSchedule Schedule, bool Succeeded)> Runs => _runs;

    /// <summary>How many runs the stopping token it was handed cancelled.</summary>
    internal int Stopped => Volatile.Read(ref _stopped);

    public async Task MonitorRunAsync(string slug, CronSchedule schedule, Func<Task<bool>> run, CancellationToken stoppingToken)
    {
        try
        {
            _runs.Enqueue((slug, schedule, await run()));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            Interlocked.Increment(ref _stopped);
            throw;
        }
    }
}
