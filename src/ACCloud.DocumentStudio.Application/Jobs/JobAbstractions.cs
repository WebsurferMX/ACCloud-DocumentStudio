using System.Text.Json;
using ACCloud.DocumentStudio.Contracts.Documents;

namespace ACCloud.DocumentStudio.Application.Jobs;

/// <summary>
/// Aviso a los workers de esta instancia de que hay un trabajo nuevo, para no
/// esperar al siguiente sondeo. Las otras instancias lo ven al sondear la tabla.
/// </summary>
public interface IDocumentJobSignal
{
    void Notify();
}

/// <summary>
/// Petición de un trabajo, guardada en <c>document_jobs.payload</c> mientras está
/// pendiente. BaseUrl es la URL pública de la API, para armar la del webhook.
/// </summary>
public sealed record DocumentJobPayload(
    string BaseUrl,
    CreateDocumentRequest? Render,
    MergeDocumentsRequest? Merge)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public DocumentOutputOptions Request =>
        (DocumentOutputOptions?)Render ?? Merge ?? throw new InvalidOperationException("El trabajo no tiene petición.");

    public string Serialize() => JsonSerializer.Serialize(this, Json);

    public static DocumentJobPayload Deserialize(string json) =>
        JsonSerializer.Deserialize<DocumentJobPayload>(json, Json)
        ?? throw new InvalidOperationException("La petición del trabajo está vacía.");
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

    /// <summary>Trabajos que procesa cada instancia al mismo tiempo.</summary>
    public int Concurrency { get; set; } = 2;

    /// <summary>Trabajos que pueden esperar en la cola (entre todas las instancias).</summary>
    public int QueueCapacity { get; set; } = 100;

    /// <summary>Cada cuánto busca trabajos nuevos una instancia que está libre.</summary>
    public int PollIntervalSeconds { get; set; } = 2;

    /// <summary>
    /// Tiempo que una instancia reserva un trabajo. Si se cae, otra lo retoma
    /// al vencer. Debe ser mayor que lo que tarda el trabajo más largo.
    /// </summary>
    public int LeaseMinutes { get; set; } = 10;

    /// <summary>Veces que se retoma un trabajo interrumpido antes de darlo por fallido.</summary>
    public int MaxAttempts { get; set; } = 3;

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
