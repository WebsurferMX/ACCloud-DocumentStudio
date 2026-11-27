using ACCloud.DocumentStudio.Application.Jobs;
using ACCloud.DocumentStudio.Domain.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ACCloud.DocumentStudio.Infrastructure.Accounts;

/// <summary>
/// Cada hora borra los trabajos asíncronos terminados hace más de
/// Jobs:RetentionDays. Los archivos se borran aparte, al vencer su URL
/// (ExpiredFileCleanupService).
/// </summary>
public sealed class RetentionCleanupService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _clock;
    private readonly ILogger<RetentionCleanupService> _logger;
    private readonly int _retentionDays;

    public RetentionCleanupService(
        IServiceScopeFactory scopes,
        TimeProvider clock,
        IOptions<JobOptions> options,
        ILogger<RetentionCleanupService> logger)
    {
        _scopes = scopes;
        _clock = clock;
        _logger = logger;
        _retentionDays = options.Value.RetentionDays;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_retentionDays <= 0)
        {
            return;
        }

        using var timer = new PeriodicTimer(Interval, _clock);

        do
        {
            try
            {
                await using var scope = _scopes.CreateAsyncScope();
                var jobs = scope.ServiceProvider.GetRequiredService<IDocumentJobRepository>();
                var deleted = await jobs.DeleteFinishedBeforeAsync(
                    _clock.GetUtcNow().UtcDateTime.AddDays(-_retentionDays), stoppingToken);

                if (deleted > 0)
                {
                    _logger.LogInformation("Retención: se borraron {Count} trabajo(s) terminado(s).", deleted);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Sin base configurada o sin conexión: se reintenta en la siguiente vuelta.
                _logger.LogInformation("Retención: no se pudo ejecutar la limpieza: {Message}", ex.Message);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
