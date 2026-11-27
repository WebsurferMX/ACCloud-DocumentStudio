using ACCloud.DocumentStudio.Application.Accounts;
using ACCloud.DocumentStudio.Application.Jobs;
using ACCloud.DocumentStudio.Domain.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ACCloud.DocumentStudio.Infrastructure.Jobs;

/// <summary>
/// Procesa la cola con N tareas en paralelo (Jobs:Concurrency). Al arrancar marca
/// como fallidos los trabajos que quedaron pendientes: su petición estaba en memoria.
/// </summary>
public sealed class DocumentJobWorker : BackgroundService
{
    public const string InterruptedMessage =
        "El servicio se reinició antes de terminar el trabajo; vuelve a enviarlo.";

    private readonly ChannelDocumentJobQueue _queue;
    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _clock;
    private readonly ILogger<DocumentJobWorker> _logger;
    private readonly int _concurrency;
    private readonly DateTime _startedAt;

    public DocumentJobWorker(
        ChannelDocumentJobQueue queue,
        IServiceScopeFactory scopes,
        TimeProvider clock,
        IOptions<JobOptions> options,
        ILogger<DocumentJobWorker> logger)
    {
        _queue = queue;
        _scopes = scopes;
        _clock = clock;
        _logger = logger;
        _concurrency = Math.Clamp(options.Value.Concurrency, 1, 32);
        _startedAt = clock.GetUtcNow().UtcDateTime;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await FailInterruptedJobsAsync(stoppingToken);

        var workers = Enumerable.Range(0, _concurrency).Select(_ => RunAsync(stoppingToken));

        await Task.WhenAll(workers);
    }

    private async Task RunAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var item in _queue.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await using var scope = _scopes.CreateAsyncScope();
                    scope.ServiceProvider.GetRequiredService<WorkspaceContext>().Set(item.WorkspaceId, item.ApiKeyId);
                    var processor = scope.ServiceProvider.GetRequiredService<DocumentJobProcessor>();

                    await processor.ProcessAsync(item, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    // Por ejemplo, la base no respondió al marcar el estado.
                    _logger.LogError(ex, "No se pudo procesar el trabajo {JobId}.", item.JobId);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task FailInterruptedJobsAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var jobs = scope.ServiceProvider.GetRequiredService<IDocumentJobRepository>();
            var count = await jobs.FailUnfinishedAsync(_startedAt, InterruptedMessage, _clock.GetUtcNow().UtcDateTime, stoppingToken);

            if (count > 0)
            {
                _logger.LogWarning("{Count} trabajo(s) pendiente(s) de una ejecución anterior se marcaron como fallidos.", count);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            // Sin base configurada o sin conexión: la API sigue funcionando sin trabajos asíncronos.
            _logger.LogInformation("No se revisaron trabajos pendientes al arrancar: {Message}", ex.Message);
        }
    }
}
