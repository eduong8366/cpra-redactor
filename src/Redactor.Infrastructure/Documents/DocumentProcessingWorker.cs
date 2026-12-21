using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Redactor.Application.Common;
using Redactor.Application.Documents;

namespace Redactor.Infrastructure.Documents;

/// <summary>
/// Drains the database job queue, then sleeps until signalled or the poll interval passes.
/// Also purges documents past their retention date. Safe to run in several instances.
/// </summary>
public sealed partial class DocumentProcessingWorker(
    IServiceScopeFactory scopes,
    JobSignal signal,
    IAgencyClock clock,
    IOptions<ProcessingOptions> options,
    ILogger<DocumentProcessingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.WorkerEnabled)
        {
            LogDisabled(logger);
            return;
        }

        var nextPurge = DateTime.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                while (await RunOneAsync(stoppingToken))
                {
                }

                if (clock.UtcNow >= nextPurge)
                {
                    await PurgeAsync(stoppingToken);
                    nextPurge = clock.UtcNow + settings.PurgeInterval;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // A database outage must not stop the worker; it tries again after the poll interval.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogLoopFailed(logger, ex.GetType().Name);
            }

            try
            {
                await signal.WaitAsync(settings.PollInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task<bool> RunOneAsync(CancellationToken stoppingToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DocumentJobProcessor>().RunNextAsync(stoppingToken);
    }

    private async Task PurgeAsync(CancellationToken stoppingToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var purged = await scope.ServiceProvider.GetRequiredService<DocumentService>().PurgeExpiredAsync(stoppingToken);
        if (purged > 0)
        {
            LogPurged(logger, purged);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The document processing worker is disabled by configuration.")]
    private static partial void LogDisabled(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "The document processing loop failed ({ExceptionType}); retrying after the poll interval.")]
    private static partial void LogLoopFailed(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Information, Message = "Purged {Count} documents past their retention date.")]
    private static partial void LogPurged(ILogger logger, int count);
}
