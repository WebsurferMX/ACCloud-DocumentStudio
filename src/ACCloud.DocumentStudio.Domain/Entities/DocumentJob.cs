using ACCloud.DocumentStudio.Domain.Enums;
using ACCloud.DocumentStudio.Domain.Exceptions;

namespace ACCloud.DocumentStudio.Domain.Entities;

/// <summary>
/// Generación asíncrona. La petición (Payload) se guarda solo mientras el trabajo
/// está pendiente, para que cualquier instancia pueda procesarlo y sobreviva a un
/// reinicio; al terminar se borra y quedan solo el estado y el resultado.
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

    /// <summary>Petición serializada (JSON) mientras el trabajo está pendiente; null al terminar.</summary>
    public string? Payload { get; private set; }

    /// <summary>Hasta cuándo lo tiene reservado la instancia que lo procesa (lease).</summary>
    public DateTime? LockedUntil { get; private set; }

    /// <summary>Veces que una instancia lo tomó; más de una significa que se interrumpió.</summary>
    public int Attempts { get; private set; }

    public bool IsFinished => Status is DocumentJobStatus.Succeeded or DocumentJobStatus.Failed;

    public static DocumentJob Create(
        Guid workspaceId,
        Guid? apiKeyId,
        DocumentJobKind kind,
        Guid? templateId,
        string? webhookUrl,
        string payload,
        DateTime now)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            throw new ArgumentException("El trabajo necesita su petición.", nameof(payload));
        }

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
            CreatedAt = now,
            Payload = payload
        };
    }

    /// <summary>
    /// Reserva el trabajo hasta <paramref name="lockedUntil"/>. En PostgreSQL lo hace
    /// el UPDATE de DocumentJobRepository.ClaimNextAsync con la misma lógica.
    /// </summary>
    public void MarkRunning(DateTime now, DateTime? lockedUntil = null)
    {
        var expiredLease = Status == DocumentJobStatus.Running && LockedUntil < now;

        if (Status != DocumentJobStatus.Queued && !expiredLease)
        {
            throw new DomainConflictException($"El trabajo está en estado {Status}; se esperaba Queued o un lease vencido.");
        }

        Status = DocumentJobStatus.Running;
        StartedAt ??= now;
        LockedUntil = lockedUntil ?? now.AddMinutes(10);
        Attempts++;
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
        Release();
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
        Release();
    }

    /// <summary>
    /// La instancia se detuvo a medias: el trabajo sigue pendiente y el lease vence
    /// ya, para que otra instancia lo retome en su siguiente sondeo.
    /// </summary>
    public void Interrupt(DateTime now)
    {
        EnsureStatus(DocumentJobStatus.Running);
        LockedUntil = now;
    }

    /// <summary>Al terminar se borra la petición (puede traer datos sensibles) y se suelta el lease.</summary>
    private void Release()
    {
        Payload = null;
        LockedUntil = null;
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
