using ACCloud.DocumentStudio.Contracts.Documents;

namespace ACCloud.DocumentStudio.Application.Jobs;

/// <summary>
/// Trabajo en cola. La petición (con los datos del documento) solo vive en memoria.
/// </summary>
/// <param name="BaseUrl">URL pública de la API, para armar la URL del webhook.</param>
/// <param name="WorkspaceId">El worker lo fija en el contexto antes de procesar.</param>
public sealed record DocumentJobWorkItem(
    Guid JobId,
    DocumentOutputOptions Request,
    string BaseUrl,
    Guid WorkspaceId,
    Guid? ApiKeyId);

public interface IDocumentJobQueue
{
    /// <summary>false si la cola está llena.</summary>
    bool TryEnqueue(DocumentJobWorkItem item);
}

public sealed record WebhookDeliveryResult(bool Delivered, int Attempts, string? LastError);

public interface IWebhookSender
{
    /// <summary>POST con reintentos. No lanza excepciones por errores de red o del receptor.</summary>
    Task<WebhookDeliveryResult> SendAsync(
        string url,
        string eventName,
        string jsonBody,
        CancellationToken cancellationToken = default);
}

/// <summary>La cola de trabajos está llena (HTTP 503).</summary>
public sealed class QueueFullException : Exception
{
    public QueueFullException()
        : base("La cola de trabajos está llena. Intenta de nuevo en unos segundos.")
    {
    }
}

/// <summary>Sección "Jobs" de la configuración.</summary>
public sealed class JobOptions
{
    public const string SectionName = "Jobs";

    /// <summary>Trabajos que se procesan al mismo tiempo.</summary>
    public int Concurrency { get; set; } = 2;

    /// <summary>Trabajos que pueden esperar en la cola.</summary>
    public int QueueCapacity { get; set; } = 100;

    /// <summary>Días que se conservan los trabajos terminados (su estado y resultado). 0 = siempre.</summary>
    public int RetentionDays { get; set; } = 30;
}

/// <summary>Sección "Webhooks" de la configuración.</summary>
public sealed class WebhookOptions
{
    public const string SectionName = "Webhooks";

    /// <summary>
    /// Clave para firmar el cuerpo (header X-DocumentStudio-Signature).
    /// Si falta, los webhooks se envían sin firma.
    /// </summary>
    public string? SigningKey { get; set; }

    public int TimeoutSeconds { get; set; } = 10;

    public int MaxAttempts { get; set; } = 3;

    /// <summary>Espera antes del intento 2, 3, …; el último valor se repite.</summary>
    public int[] RetryDelaysSeconds { get; set; } = [5, 30];

    /// <summary>
    /// Permite enviar a localhost y redes privadas. Solo para desarrollo:
    /// en producción abriría la red interna a cualquiera que llame la API.
    /// </summary>
    public bool AllowPrivateNetworks { get; set; }
}
