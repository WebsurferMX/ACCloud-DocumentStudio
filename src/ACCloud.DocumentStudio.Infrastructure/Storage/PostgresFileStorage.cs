using ACCloud.DocumentStudio.Application.Delivery;
using ACCloud.DocumentStudio.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ACCloud.DocumentStudio.Infrastructure.Storage;

/// <summary>
/// Archivos generados en la tabla <c>document_studio.generated_files</c>. Cualquier
/// instancia de la API puede servirlos, a diferencia del disco local.
/// </summary>
public sealed class PostgresFileStorage : IFileStorage
{
    private readonly DocumentStudioDbContext _context;
    private readonly TimeProvider _clock;

    public PostgresFileStorage(DocumentStudioDbContext context, TimeProvider clock)
    {
        _context = context;
        _clock = clock;
    }

    public async Task<StoredFile> SaveAsync(
        byte[] content,
        string fileName,
        string contentType,
        DateTime expiresAt,
        CancellationToken cancellationToken = default)
    {
        var record = new GeneratedFileRecord
        {
            Id = Guid.NewGuid(),
            FileName = fileName.Length <= 200 ? fileName : fileName[..200],
            ContentType = contentType,
            Size = content.LongLength,
            CreatedAt = _clock.GetUtcNow().UtcDateTime,
            ExpiresAt = DateTime.SpecifyKind(expiresAt, DateTimeKind.Utc),
            Content = content
        };

        _context.GeneratedFiles.Add(record);
        await _context.SaveChangesAsync(cancellationToken);

        // El contenido ya está en la base; no hace falta seguir rastreándolo en memoria.
        _context.Entry(record).State = EntityState.Detached;

        return ToStoredFile(record);
    }

    public async Task<(StoredFile Info, Stream Content)?> OpenAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var record = await _context.GeneratedFiles.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, cancellationToken);

        return record is null ? null : (ToStoredFile(record), new MemoryStream(record.Content, writable: false));
    }

    public Task<int> DeleteExpiredAsync(DateTime now, CancellationToken cancellationToken = default)
    {
        return _context.GeneratedFiles.Where(f => f.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
    }

    private static StoredFile ToStoredFile(GeneratedFileRecord record) =>
        new(record.Id, record.FileName, record.ContentType, record.Size, record.CreatedAt, record.ExpiresAt);
}
