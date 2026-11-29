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

    /// <summary>
    /// Procesa un trabajo ya reservado por esta instancia (estado Running, con lease).
    /// La petición sale de <see cref="DocumentJob.Payload"/>.
    /// </summary>
    public async Task ProcessAsync(DocumentJob job, CancellationToken cancellationToken)
    {
        if (job is not { Status: DocumentJobStatus.Running, Payload: { } json })
        {
            _logger.LogWarning("Trabajo {JobId} omitido: no está reservado o no tiene petición.", job.Id);
            return;
        }

        var baseUrl = string.Empty;

        try
        {
            var payload = DocumentJobPayload.Deserialize(json);
            baseUrl = payload.BaseUrl;

            var document = payload switch
            {
                { Render: { } render } => await _documents.RenderAsync(render, cancellationToken),
                { Merge: { } merge } => await _documents.MergeAsync(merge, cancellationToken),
                _ => throw new InvalidOperationException("El trabajo no tiene una petición reconocible.")
            };

            var stored = await _delivery.SaveAsync(document, payload.Request.Expiration, cancellationToken);

            job.MarkSucceeded(stored.Id, stored.FileName, stored.ContentType, stored.Size, stored.ExpiresAt, Now);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // El servicio se está deteniendo: se suelta el lease para que otra instancia
            // (o esta misma al reiniciar) lo retome, en lugar de darlo por fallido.
            job.Interrupt(Now);
            await _jobs.SaveChangesAsync(CancellationToken.None);
            throw;
        }
        catch (Exception ex)
        {
            job.MarkFailed(ErrorMessage(ex), Now);
        }

        await _jobs.SaveChangesAsync(CancellationToken.None);

        _logger.LogInformation("Trabajo {JobId} terminó con estado {Status} (intento {Attempt}).", job.Id, job.Status, job.Attempts);

        if (job.WebhookStatus == WebhookStatus.Pending && baseUrl.Length > 0)
        {
            await NotifyAsync(job, baseUrl, cancellationToken);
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
