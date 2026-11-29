namespace ACCloud.DocumentStudio.Application.Delivery;

/// <summary>Archivo generado y guardado para descargarse por URL.</summary>
public sealed record StoredFile(
    Guid Id,
    string FileName,
    string ContentType,
    long Size,
    DateTime CreatedAt,
    DateTime ExpiresAt);

/// <summary>Almacenamiento de archivos generados (disco local; S3 o Azure Blob más adelante).</summary>
public interface IFileStorage
{
    Task<StoredFile> SaveAsync(
        byte[] content,
        string fileName,
        string contentType,
        DateTime expiresAt,
        CancellationToken cancellationToken = default);

    /// <summary>null si no existe. Quien llama cierra el stream.</summary>
    Task<(StoredFile Info, Stream Content)?> OpenAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Borra los archivos vencidos. Devuelve cuántos borró.</summary>
    Task<int> DeleteExpiredAsync(DateTime now, CancellationToken cancellationToken = default);
}

/// <summary>Firma y valida las URLs de descarga.</summary>
public interface IFileUrlSigner
{
    /// <summary>URL absoluta: {baseUrl}/api/v1/files/{id}?expires=…&amp;signature=…</summary>
    string CreateUrl(string baseUrl, Guid fileId, DateTime expiresAt);

    /// <summary>Firma correcta para ese id y esa expiración (no revisa si ya venció).</summary>
    bool IsValid(Guid fileId, long expiresUnixSeconds, string? signature);
}

/// <summary>Opciones de entrega por URL. Sección "Storage" de la configuración.</summary>
public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    /// <summary>
    /// postgres (por defecto): archivos en la base, los sirve cualquier instancia.
    /// local: carpeta LocalPath; solo para una instancia o pruebas sin base.
    /// </summary>
    public string Provider { get; set; } = "postgres";

    /// <summary>Solo con Provider=local: carpeta de los archivos; relativa a la carpeta de la API si no es absoluta.</summary>
    public string LocalPath { get; set; } = "App_Data/files";

    /// <summary>
    /// Clave para firmar URLs (mínimo 32 caracteres). Si falta, se genera una al
    /// arrancar y las URLs dejan de servir cuando la API se reinicia.
    /// </summary>
    public string? SigningKey { get; set; }

    /// <summary>
    /// URL pública de la API (p. ej. https://docs.accloud.mx). Si falta, se usa
    /// la de la petición. Necesaria detrás de un proxy.
    /// </summary>
    public string? PublicBaseUrl { get; set; }

    public int DefaultExpirationMinutes { get; set; } = 60;

    /// <summary>Por defecto 7 días.</summary>
    public int MaxExpirationMinutes { get; set; } = 10080;

    public int CleanupIntervalMinutes { get; set; } = 10;
}
