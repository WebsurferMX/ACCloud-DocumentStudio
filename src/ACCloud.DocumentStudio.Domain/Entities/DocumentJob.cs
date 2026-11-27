using ACCloud.DocumentStudio.Domain.Enums;
using ACCloud.DocumentStudio.Domain.Exceptions;

namespace ACCloud.DocumentStudio.Domain.Entities;

/// <summary>
/// Generación asíncrona. Solo guarda el estado y el resultado; los datos de la
/// petición viven en memoria mientras el trabajo está en cola y nunca se guardan.
/// </summary>
public sealed class DocumentJob
{
    public const int MaxErrorLength = 2000;
    public const int MaxWebhookUrlLength = 2000;
    public const int MaxFileNameLength = 200;

    private DocumentJob()
    {
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    /// <summary>API key que lo creó (para atribuir el consumo).</summary>
    public Guid? ApiKeyId { get; private set; }

    public DocumentJobKind Kind { get; private set; }

    public DocumentJobStatus Status { get; private set; }

    /// <summary>Plantilla usada (solo en trabajos de una plantilla).</summary>
    public Guid? TemplateId { get; private set; }

    public string? Error { get; private set; }

    public Guid? FileId { get; private set; }

    public string? FileName { get; private set; }

    public string? ContentType { get; private set; }

    public long? FileSize { get; private set; }

    public DateTime? FileExpiresAt { get; private set; }

    public string? WebhookUrl { get; private set; }

    public WebhookStatus WebhookStatus { get; private set; }

    public int WebhookAttempts { get; private set; }

    public string? WebhookLastError { get; private set; }

    public DateTime? WebhookDeliveredAt { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime? StartedAt { get; private set; }

    public DateTime? CompletedAt { get; private set; }

    public bool IsFinished => Status is DocumentJobStatus.Succeeded or DocumentJobStatus.Failed;

    public static DocumentJob Create(
        Guid workspaceId,
        Guid? apiKeyId,
        DocumentJobKind kind,
        Guid? templateId,
        string? webhookUrl,
        DateTime now)
    {
        if (webhookUrl?.Length > MaxWebhookUrlLength)
        {
            throw new DomainValidationException($"webhookUrl no puede tener más de {MaxWebhookUrlLength} caracteres.");
        }

        var hasWebhook = !string.IsNullOrWhiteSpace(webhookUrl);

        return new DocumentJob
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            ApiKeyId = apiKeyId,
            Kind = kind,
            Status = DocumentJobStatus.Queued,
            TemplateId = templateId,
            WebhookUrl = hasWebhook ? webhookUrl!.Trim() : null,
            WebhookStatus = hasWebhook ? WebhookStatus.Pending : WebhookStatus.None,
            CreatedAt = now
        };
    }

    public void MarkRunning(DateTime now)
    {
        EnsureStatus(DocumentJobStatus.Queued);

        Status = DocumentJobStatus.Running;
        StartedAt = now;
    }

    public void MarkSucceeded(
        Guid fileId,
        string fileName,
        string contentType,
        long fileSize,
        DateTime expiresAt,
        DateTime now)
    {
        EnsureStatus(DocumentJobStatus.Running);

        Status = DocumentJobStatus.Succeeded;
        FileId = fileId;
        FileName = Truncate(fileName, MaxFileNameLength);
        ContentType = contentType;
        FileSize = fileSize;
        FileExpiresAt = expiresAt;
        CompletedAt = now;
    }

    public void MarkFailed(string error, DateTime now)
    {
        if (IsFinished)
        {
            throw new DomainConflictException($"El trabajo ya terminó con estado {Status}.");
        }

        Status = DocumentJobStatus.Failed;
        Error = Truncate(string.IsNullOrWhiteSpace(error) ? "Error desconocido." : error, MaxErrorLength);
        CompletedAt = now;
    }

    /// <summary>Registra el resultado de la entrega del webhook (con todos sus intentos).</summary>
    public void RecordWebhookDelivery(bool delivered, int attempts, string? lastError, DateTime now)
    {
        if (WebhookStatus == WebhookStatus.None)
        {
            throw new DomainConflictException("El trabajo no tiene webhook.");
        }

        WebhookAttempts += attempts;
        WebhookStatus = delivered ? WebhookStatus.Delivered : WebhookStatus.Failed;
        WebhookLastError = delivered ? null : Truncate(lastError ?? "Error desconocido.", MaxErrorLength);
        WebhookDeliveredAt = delivered ? now : null;
    }

    private void EnsureStatus(DocumentJobStatus expected)
    {
        if (Status != expected)
        {
            throw new DomainConflictException($"El trabajo está en estado {Status}; se esperaba {expected}.");
        }
    }

    private static string Truncate(string value, int length) =>
        value.Length <= length ? value : value[..length];
}
