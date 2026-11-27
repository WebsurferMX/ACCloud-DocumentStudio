namespace ACCloud.DocumentStudio.Contracts.Documents;

/// <summary>Respuesta con output=url: el archivo se descarga de una URL firmada que expira.</summary>
public sealed class DocumentUrlResponse
{
    /// <summary>null si el archivo ya expiró.</summary>
    public string? Url { get; init; }

    public string FileName { get; init; } = string.Empty;

    public string ContentType { get; init; } = string.Empty;

    public long Size { get; init; }

    public DateTime ExpiresAt { get; init; }

    /// <summary>Solo png.</summary>
    public int? TotalPages { get; init; }
}

/// <summary>Estado de un trabajo asíncrono. Es también el cuerpo del webhook.</summary>
public sealed class DocumentJobResponse
{
    public Guid Id { get; init; }

    /// <summary>Render | Merge</summary>
    public string Kind { get; init; } = string.Empty;

    /// <summary>Queued | Running | Succeeded | Failed</summary>
    public string Status { get; init; } = string.Empty;

    public Guid? TemplateId { get; init; }

    public DateTime CreatedAt { get; init; }

    public DateTime? StartedAt { get; init; }

    public DateTime? CompletedAt { get; init; }

    /// <summary>Solo si Status = Failed.</summary>
    public string? Error { get; init; }

    /// <summary>Solo si Status = Succeeded. Url es null si el archivo ya expiró.</summary>
    public DocumentUrlResponse? Result { get; init; }

    public WebhookStatusResponse? Webhook { get; init; }
}

public sealed class WebhookStatusResponse
{
    public string Url { get; init; } = string.Empty;

    /// <summary>Pending | Delivered | Failed</summary>
    public string Status { get; init; } = string.Empty;

    public int Attempts { get; init; }

    public string? LastError { get; init; }

    public DateTime? DeliveredAt { get; init; }
}
