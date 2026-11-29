using ACCloud.DocumentStudio.Application.Accounts;
using ACCloud.DocumentStudio.Application.Delivery;
using ACCloud.DocumentStudio.Application.Documents;
using ACCloud.DocumentStudio.Application.Exceptions;
using ACCloud.DocumentStudio.Contracts.Documents;
using ACCloud.DocumentStudio.Domain.Entities;
using ACCloud.DocumentStudio.Domain.Enums;
using ACCloud.DocumentStudio.Domain.Interfaces;

namespace ACCloud.DocumentStudio.Application.Jobs;

public interface IDocumentJobService
{
    Task<DocumentJobResponse> EnqueueAsync(CreateDocumentRequest request, string baseUrl, CancellationToken cancellationToken = default);

    Task<DocumentJobResponse> EnqueueAsync(MergeDocumentsRequest request, string baseUrl, CancellationToken cancellationToken = default);

    Task<DocumentJobResponse> GetAsync(Guid id, string baseUrl, CancellationToken cancellationToken = default);

    /// <summary>Trabajos recientes del workspace, del más nuevo al más viejo (limit de 1 a 100; por defecto 20).</summary>
    Task<IReadOnlyList<DocumentJobResponse>> ListRecentAsync(int? limit, string baseUrl, CancellationToken cancellationToken = default);
}

public sealed class DocumentJobService : IDocumentJobService
{
    private readonly IDocumentJobRepository _jobs;
    private readonly IDocumentService _documents;
    private readonly IDocumentJobSignal _signal;
    private readonly IDocumentDelivery _delivery;
    private readonly TimeProvider _clock;
    private readonly IWorkspaceContext _workspace;
    private readonly JobOptions _options;

    public DocumentJobService(
        IDocumentJobRepository jobs,
        IDocumentService documents,
        IDocumentJobSignal signal,
        IDocumentDelivery delivery,
        TimeProvider clock,
        IWorkspaceContext workspace,
        Microsoft.Extensions.Options.IOptions<JobOptions> options)
    {
        _jobs = jobs;
        _documents = documents;
        _signal = signal;
        _delivery = delivery;
        _clock = clock;
        _workspace = workspace;
        _options = options.Value;
    }

    public async Task<DocumentJobResponse> EnqueueAsync(
        CreateDocumentRequest request,
        string baseUrl,
        CancellationToken cancellationToken = default)
    {
        DocumentOutputValidator.ValidateDelivery(request, _delivery.MaxExpirationMinutes, isAsync: true);
        await _documents.ValidateAsync(request, cancellationToken);

        return await EnqueueAsync(DocumentJobKind.Render, request.TemplateId, request, baseUrl, cancellationToken);
    }

    public async Task<DocumentJobResponse> EnqueueAsync(
        MergeDocumentsRequest request,
        string baseUrl,
        CancellationToken cancellationToken = default)
    {
        DocumentOutputValidator.ValidateDelivery(request, _delivery.MaxExpirationMinutes, isAsync: true);
        await _documents.ValidateAsync(request, cancellationToken);

        return await EnqueueAsync(DocumentJobKind.Merge, null, request, baseUrl, cancellationToken);
    }

    public async Task<DocumentJobResponse> GetAsync(Guid id, string baseUrl, CancellationToken cancellationToken = default)
    {
        var job = await _jobs.GetAsync(id, cancellationToken)
                  ?? throw new NotFoundException($"El trabajo '{id}' no existe.");

        return DocumentJobMapper.ToResponse(job, _delivery, baseUrl, includeWebhook: true);
    }

    public const int DefaultListLimit = 20;

    public const int MaxListLimit = 100;

    public async Task<IReadOnlyList<DocumentJobResponse>> ListRecentAsync(
        int? limit,
        string baseUrl,
        CancellationToken cancellationToken = default)
    {
        var take = Math.Clamp(limit ?? DefaultListLimit, 1, MaxListLimit);
        var jobs = await _jobs.ListRecentAsync(take, cancellationToken);

        return jobs
            .Select(j => DocumentJobMapper.ToResponse(j, _delivery, baseUrl, includeWebhook: true))
            .ToList();
    }

    private async Task<DocumentJobResponse> EnqueueAsync(
        DocumentJobKind kind,
        Guid? templateId,
        DocumentOutputOptions request,
        string baseUrl,
        CancellationToken cancellationToken)
    {
        if (await _jobs.CountQueuedAsync(cancellationToken) >= Math.Max(1, _options.QueueCapacity))
        {
            throw new QueueFullException();
        }

        var payload = new DocumentJobPayload(
            baseUrl,
            request as CreateDocumentRequest,
            request as MergeDocumentsRequest);

        var job = DocumentJob.Create(
            WorkspaceContext.Require(_workspace),
            _workspace.ApiKeyId,
            kind,
            templateId,
            request.WebhookUrl,
            payload.Serialize(),
            _clock.GetUtcNow().UtcDateTime);

        _jobs.Add(job);
        await _jobs.SaveChangesAsync(cancellationToken);

        // Esta instancia lo toma de inmediato si tiene un worker libre; si no, cualquier otra al sondear.
        _signal.Notify();

        return DocumentJobMapper.ToResponse(job, _delivery, baseUrl, includeWebhook: true);
    }
}

internal static class DocumentJobMapper
{
    public static DocumentJobResponse ToResponse(
        DocumentJob job,
        IDocumentDelivery delivery,
        string baseUrl,
        bool includeWebhook)
    {
        DocumentUrlResponse? result = null;

        if (job is { Status: DocumentJobStatus.Succeeded, FileId: { } fileId, FileExpiresAt: { } expiresAt })
        {
            result = new DocumentUrlResponse
            {
                Url = delivery.CreateUrl(baseUrl, fileId, expiresAt),
                FileName = job.FileName ?? string.Empty,
                ContentType = job.ContentType ?? string.Empty,
                Size = job.FileSize ?? 0,
                ExpiresAt = expiresAt
            };
        }

        return new DocumentJobResponse
        {
            Id = job.Id,
            Kind = job.Kind.ToString(),
            Status = job.Status.ToString(),
            TemplateId = job.TemplateId,
            CreatedAt = job.CreatedAt,
            StartedAt = job.StartedAt,
            CompletedAt = job.CompletedAt,
            Error = job.Error,
            Result = result,
            Webhook = includeWebhook && job.WebhookUrl is { } url
                ? new WebhookStatusResponse
                {
                    Url = url,
                    Status = job.WebhookStatus.ToString(),
                    Attempts = job.WebhookAttempts,
                    LastError = job.WebhookLastError,
                    DeliveredAt = job.WebhookDeliveredAt
                }
                : null
        };
    }
}
