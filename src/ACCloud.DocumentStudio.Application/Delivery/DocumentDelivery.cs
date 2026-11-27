using ACCloud.DocumentStudio.Application.Documents;
using ACCloud.DocumentStudio.Contracts.Documents;
using Microsoft.Extensions.Options;

namespace ACCloud.DocumentStudio.Application.Delivery;

public interface IDocumentDelivery
{
    /// <summary>Duración máxima de las URLs (Storage:MaxExpirationMinutes).</summary>
    int MaxExpirationMinutes { get; }

    /// <summary>Guarda el documento y devuelve su URL firmada.</summary>
    Task<DocumentUrlResponse> StoreAsync(
        RenderedDocument document,
        int? expirationMinutes,
        string baseUrl,
        CancellationToken cancellationToken = default);

    /// <summary>Guarda el documento sin armar la URL (trabajos asíncronos).</summary>
    Task<StoredFile> SaveAsync(
        RenderedDocument document,
        int? expirationMinutes,
        CancellationToken cancellationToken = default);

    /// <summary>URL del archivo; null si ya expiró.</summary>
    string? CreateUrl(string baseUrl, Guid fileId, DateTime expiresAt);
}

public sealed class DocumentDelivery : IDocumentDelivery
{
    private readonly IFileStorage _storage;
    private readonly IFileUrlSigner _signer;
    private readonly TimeProvider _clock;
    private readonly StorageOptions _options;

    public DocumentDelivery(
        IFileStorage storage,
        IFileUrlSigner signer,
        TimeProvider clock,
        IOptions<StorageOptions> options)
    {
        _storage = storage;
        _signer = signer;
        _clock = clock;
        _options = options.Value;
    }

    public int MaxExpirationMinutes =>
        Math.Max(1, _options.MaxExpirationMinutes);

    public async Task<DocumentUrlResponse> StoreAsync(
        RenderedDocument document,
        int? expirationMinutes,
        string baseUrl,
        CancellationToken cancellationToken = default)
    {
        var stored = await SaveAsync(document, expirationMinutes, cancellationToken);

        return new DocumentUrlResponse
        {
            Url = _signer.CreateUrl(baseUrl, stored.Id, stored.ExpiresAt),
            FileName = stored.FileName,
            ContentType = stored.ContentType,
            Size = stored.Size,
            ExpiresAt = stored.ExpiresAt,
            TotalPages = document.TotalPages
        };
    }

    public Task<StoredFile> SaveAsync(
        RenderedDocument document,
        int? expirationMinutes,
        CancellationToken cancellationToken = default)
    {
        var minutes = Math.Min(expirationMinutes ?? _options.DefaultExpirationMinutes, MaxExpirationMinutes);
        var expiresAt = _clock.GetUtcNow().UtcDateTime.AddMinutes(minutes);

        // Sin fracciones de segundo: la URL firma la expiración en segundos.
        expiresAt = new DateTime(expiresAt.Ticks - expiresAt.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);

        return _storage.SaveAsync(document.Content, document.FileName, document.ContentType, expiresAt, cancellationToken);
    }

    public string? CreateUrl(string baseUrl, Guid fileId, DateTime expiresAt)
    {
        return expiresAt <= _clock.GetUtcNow().UtcDateTime
            ? null
            : _signer.CreateUrl(baseUrl, fileId, expiresAt);
    }
}
