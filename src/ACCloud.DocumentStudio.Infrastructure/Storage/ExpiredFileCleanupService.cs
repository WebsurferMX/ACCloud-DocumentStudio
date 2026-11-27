using ACCloud.DocumentStudio.Application.Delivery;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ACCloud.DocumentStudio.Infrastructure.Storage;

/// <summary>Borra periódicamente los archivos vencidos.</summary>
public sealed class ExpiredFileCleanupService : BackgroundService
{
    private readonly IFileStorage _storage;
    private readonly TimeProvider _clock;
    private readonly ILogger<ExpiredFileCleanupService> _logger;
    private readonly TimeSpan _interval;

    public ExpiredFileCleanupService(
        IFileStorage storage,
        TimeProvider clock,
        IOptions<StorageOptions> options,
        ILogger<ExpiredFileCleanupService> logger)
    {
        _storage = storage;
        _clock = clock;
        _logger = logger;
        _interval = TimeSpan.FromMinutes(Math.Max(1, options.Value.CleanupIntervalMinutes));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_interval, _clock);

        do
        {
            try
            {
                var deleted = await _storage.DeleteExpiredAsync(_clock.GetUtcNow().UtcDateTime, stoppingToken);

                if (deleted > 0)
                {
                    _logger.LogInformation("Se borraron {Count} archivo(s) vencido(s).", deleted);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al borrar archivos vencidos.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }
}
