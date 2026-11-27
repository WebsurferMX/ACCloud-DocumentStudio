using System.Text.Json;
using ACCloud.DocumentStudio.Application.Delivery;
using ACCloud.DocumentStudio.Application.Documents;
using ACCloud.DocumentStudio.Application.Exceptions;
using ACCloud.DocumentStudio.Contracts.Documents;
using ACCloud.DocumentStudio.Domain.Entities;
using ACCloud.DocumentStudio.Domain.Enums;
using ACCloud.DocumentStudio.Domain.Exceptions;
using ACCloud.DocumentStudio.Domain.Interfaces;
using ACCloud.DocumentStudio.Rendering.Abstractions;
using Microsoft.Extensions.Logging;

namespace ACCloud.DocumentStudio.Application.Jobs;

/// <summary>Ejecuta un trabajo de la cola: genera, guarda el archivo y avisa al webhook.</summary>
public sealed class DocumentJobProcessor
{
    public const string SucceededEvent = "document.succeeded";
    public const string FailedEvent = "document.failed";

    private static readonly JsonSerializerOptions WebhookJson = new(JsonSerializerDefaults.Web);

    private readonly IDocumentJobRepository _jobs;
    private readonly IDocumentService _documents;
    private readonly IDocumentDelivery _delivery;
    private readonly IWebhookSender _webhooks;
    private readonly TimeProvider _clock;
    private readonly ILogger<DocumentJobProcessor> _logger;

    public DocumentJobProcessor(
        IDocumentJobRepository jobs,
        IDocumentService documents,
        IDocumentDelivery delivery,
        IWebhookSender webhooks,
        TimeProvider clock,
        ILogger<DocumentJobProcessor> logger)
    {
        _jobs = jobs;
        _documents = documents;
        _delivery = delivery;
        _webhooks = webhooks;
        _clock = clock;
        _logger = logger;
    }

    public async Task ProcessAsync(DocumentJobWorkItem item, CancellationToken cancellationToken)
    {
        var job = await _jobs.GetAsync(item.JobId, cancellationToken);

        if (job is not { Status: DocumentJobStatus.Queued })
        {
            _logger.LogWarning("Trabajo {JobId} omitido: no existe o ya no está en cola.", item.JobId);
            return;
        }

        job.MarkRunning(Now);
        await _jobs.SaveChangesAsync(cancellationToken);

        try
        {
            var document = item.Request switch
            {
                CreateDocumentRequest render => await _documents.RenderAsync(render, cancellationToken),
                MergeDocumentsRequest merge => await _documents.MergeAsync(merge, cancellationToken),
                _ => throw new InvalidOperationException($"Tipo de petición no soportado: {item.Request.GetType().Name}")
            };

            var stored = await _delivery.SaveAsync(document, item.Request.Expiration, cancellationToken);

            job.MarkSucceeded(stored.Id, stored.FileName, stored.ContentType, stored.Size, stored.ExpiresAt, Now);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            job.MarkFailed("El servicio se detuvo antes de terminar el trabajo; vuelve a enviarlo.", Now);
            await _jobs.SaveChangesAsync(CancellationToken.None);
            throw;
        }
        catch (Exception ex)
        {
            job.MarkFailed(ErrorMessage(ex), Now);
        }

        await _jobs.SaveChangesAsync(CancellationToken.None);

        _logger.LogInformation("Trabajo {JobId} terminó con estado {Status}.", job.Id, job.Status);

        if (job.WebhookStatus == WebhookStatus.Pending)
        {
            await NotifyAsync(job, item.BaseUrl, cancellationToken);
        }
    }

    private async Task NotifyAsync(DocumentJob job, string baseUrl, CancellationToken cancellationToken)
    {
        var eventName = job.Status == DocumentJobStatus.Succeeded ? SucceededEvent : FailedEvent;
        var body = JsonSerializer.Serialize(
            new
            {
                @event = eventName,
                job = DocumentJobMapper.ToResponse(job, _delivery, baseUrl, includeWebhook: false)
            },
            WebhookJson);

        var result = await _webhooks.SendAsync(job.WebhookUrl!, eventName, body, cancellationToken);

        job.RecordWebhookDelivery(result.Delivered, result.Attempts, result.LastError, Now);
        await _jobs.SaveChangesAsync(CancellationToken.None);

        if (!result.Delivered)
        {
            _logger.LogWarning(
                "Webhook del trabajo {JobId} no entregado tras {Attempts} intento(s): {Error}",
                job.Id, result.Attempts, result.LastError);
        }
    }

    private string ErrorMessage(Exception exception)
    {
        switch (exception)
        {
            case DocumentValidationException or DomainValidationException or NotFoundException:
                return exception.Message;

            default:
                _logger.LogError(exception, "Error inesperado al procesar un trabajo.");
                return "Error interno al generar el documento.";
        }
    }

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;
}
