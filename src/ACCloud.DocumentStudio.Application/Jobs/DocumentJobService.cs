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
}

public sealed class DocumentJobService : IDocumentJobService
{
    private readonly IDocumentJobRepository _jobs;
    private readonly IDocumentService _documents;
    private readonly IDocumentJobQueue _queue;
    private readonly IDocumentDelivery _delivery;
    private readonly TimeProvider _clock;
    private readonly IWorkspaceContext _workspace;

    public DocumentJobService(
        IDocumentJobRepository jobs,
        IDocumentService documents,
        IDocumentJobQueue queue,
        IDocumentDelivery delivery,
        TimeProvider clock,
        IWorkspaceContext workspace)
    {
        _jobs = jobs;
        _documents = documents;
        _queue = queue;
        _delivery = delivery;
        _clock = clock;
        _workspace = workspace;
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

    private async Task<DocumentJobResponse> EnqueueAsync(
        DocumentJobKind kind,
        Guid? templateId,
        DocumentOutputOptions request,
        string baseUrl,
        CancellationToken cancellationToken)
    {
        var workspaceId = WorkspaceContext.Require(_workspace);
        var job = DocumentJob.Create(workspaceId, _workspace.ApiKeyId, kind, templateId, request.WebhookUrl, _clock.GetUtcNow().UtcDateTime);

        _jobs.Add(job);
        await _jobs.SaveChangesAsync(cancellationToken);

        if (!_queue.TryEnqueue(new DocumentJobWorkItem(job.Id, request, baseUrl, workspaceId, _workspace.ApiKeyId)))
        {
            job.MarkFailed("La cola de trabajos estaba llena.", _clock.GetUtcNow().UtcDateTime);
            await _jobs.SaveChangesAsync(CancellationToken.None);

            throw new QueueFullException();
        }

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
