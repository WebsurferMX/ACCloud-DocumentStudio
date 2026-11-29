using ACCloud.DocumentStudio.Application.Accounts;
using ACCloud.DocumentStudio.Application.Jobs;
using ACCloud.DocumentStudio.Domain.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ACCloud.DocumentStudio.Infrastructure.Jobs;

/// <summary>Despierta a los workers de esta instancia cuando se encola un trabajo.</summary>
public sealed class DocumentJobSignal : IDocumentJobSignal
{
    private readonly SemaphoreSlim _semaphore = new(0, int.MaxValue);

    public void Notify() => _semaphore.Release();

    /// <summary>Espera un aviso o hasta que pase el intervalo de sondeo.</summary>
    public Task WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        _semaphore.WaitAsync(timeout, cancellationToken);
}

/// <summary>
/// Cola durable en PostgreSQL. Cada instancia corre N workers (Jobs:Concurrency)
/// que toman trabajos con FOR UPDATE SKIP LOCKED: varias instancias se reparten
/// la cola sin duplicar trabajos. Si una instancia se cae, su lease vence y otra
/// retoma el trabajo (hasta Jobs:MaxAttempts veces).
/// </summary>
public sealed class DocumentJobWorker : BackgroundService
{
    public const string AbandonedMessage =
        "El trabajo se interrumpió varias veces (la instancia que lo procesaba se detuvo); vuelve a enviarlo.";

    private readonly DocumentJobSignal _signal;
    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _clock;
    private readonly ILogger<DocumentJobWorker> _logger;
    private readonly JobOptions _options;

    public DocumentJobWorker(
        DocumentJobSignal signal,
        IServiceScopeFactory scopes,
        TimeProvider clock,
        IOptions<JobOptions> options,
        ILogger<DocumentJobWorker> logger)
    {
        _signal = signal;
        _scopes = scopes;
        _clock = clock;
        _logger = logger;
        _options = options.Value;
    }

    private TimeSpan PollInterval => TimeSpan.FromSeconds(Math.Clamp(_options.PollIntervalSeconds, 1, 60));

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var workers = Enumerable.Range(0, Math.Clamp(_options.Concurrency, 1, 32)).Select(_ => RunAsync(stoppingToken));

        return Task.WhenAll(workers);
    }

    private async Task RunAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            bool processed;

            try
            {
                processed = await ProcessNextAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Sin base configurada o sin conexión: se reintenta en el siguiente sondeo.
                _logger.LogDebug(ex, "No se pudo revisar la cola de trabajos.");
                processed = false;
            }

            if (!processed)
            {
                try
                {
                    await _signal.WaitAsync(PollInterval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    /// <summary>Toma y procesa un trabajo. false si no había ninguno.</summary>
    internal async Task<bool> ProcessNextAsync(CancellationToken stoppingToken)
    {
        Guid jobId;

        await using (var scope = _scopes.CreateAsyncScope())
        {
            var jobs = scope.ServiceProvider.GetRequiredService<IDocumentJobRepository>();
            var now = _clock.GetUtcNow().UtcDateTime;
            var maxAttempts = Math.Max(1, _options.MaxAttempts);

            var abandoned = await jobs.FailAbandonedAsync(now, maxAttempts, AbandonedMessage, stoppingToken);
            if (abandoned > 0)
            {
                _logger.LogWarning("{Count} trabajo(s) se dieron por fallidos tras {Max} interrupciones.", abandoned, maxAttempts);
            }

            var claimed = await jobs.ClaimNextAsync(now, now.AddMinutes(Math.Max(1, _options.LeaseMinutes)), maxAttempts, stoppingToken);
            if (claimed is null)
            {
                return false;
            }

            jobId = claimed.Value;
        }

        // Scope propio por trabajo: el filtro de workspace se fija con el del trabajo.
        await using var jobScope = _scopes.CreateAsyncScope();
        var repository = jobScope.ServiceProvider.GetRequiredService<IDocumentJobRepository>();
        var job = await repository.GetAsync(jobId, stoppingToken);

        if (job is null)
        {
            return true;
        }

        jobScope.ServiceProvider.GetRequiredService<WorkspaceContext>().Set(job.WorkspaceId, job.ApiKeyId);

        try
        {
            await jobScope.ServiceProvider.GetRequiredService<DocumentJobProcessor>().ProcessAsync(job, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Por ejemplo, la base no respondió al guardar el resultado: el lease vence y se reintenta.
            _logger.LogError(ex, "No se pudo terminar el trabajo {JobId}; se reintentará al vencer su lease.", jobId);
        }

        return true;
    }
}
