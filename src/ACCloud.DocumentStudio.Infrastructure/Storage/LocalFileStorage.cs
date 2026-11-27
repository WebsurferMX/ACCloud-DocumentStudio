using System.Text.Json;
using ACCloud.DocumentStudio.Application.Delivery;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ACCloud.DocumentStudio.Infrastructure.Storage;

/// <summary>
/// Guarda cada archivo como <c>{id}.bin</c> más <c>{id}.json</c> con sus datos.
/// El .json se escribe al final y se borra primero: un archivo sin .json no existe.
/// </summary>
public sealed class LocalFileStorage : IFileStorage
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Un .bin sin .json más viejo que esto quedó de una escritura interrumpida.</summary>
    private static readonly TimeSpan OrphanAge = TimeSpan.FromHours(1);

    private readonly string _root;
    private readonly TimeProvider _clock;

    public LocalFileStorage(IOptions<StorageOptions> options, IHostEnvironment environment, TimeProvider clock)
    {
        var path = options.Value.LocalPath;

        _root = Path.IsPathRooted(path) ? path : Path.Combine(environment.ContentRootPath, path);
        _clock = clock;

        Directory.CreateDirectory(_root);
    }

    internal string Root => _root;

    public async Task<StoredFile> SaveAsync(
        byte[] content,
        string fileName,
        string contentType,
        DateTime expiresAt,
        CancellationToken cancellationToken = default)
    {
        var info = new StoredFile(
            Guid.NewGuid(),
            fileName,
            contentType,
            content.LongLength,
            _clock.GetUtcNow().UtcDateTime,
            DateTime.SpecifyKind(expiresAt, DateTimeKind.Utc));

        await WriteAtomicAsync(ContentPath(info.Id), content, cancellationToken);
        await WriteAtomicAsync(MetadataPath(info.Id), JsonSerializer.SerializeToUtf8Bytes(info, Json), cancellationToken);

        return info;
    }

    public async Task<(StoredFile Info, Stream Content)?> OpenAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var info = await ReadMetadataAsync(MetadataPath(id), cancellationToken);

        if (info is null)
        {
            return null;
        }

        try
        {
            Stream stream = new FileStream(
                ContentPath(id), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81920, useAsync: true);

            return (info, stream);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    public async Task<int> DeleteExpiredAsync(DateTime now, CancellationToken cancellationToken = default)
    {
        var deleted = 0;

        foreach (var metadata in Directory.EnumerateFiles(_root, "*.json"))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var info = await ReadMetadataAsync(metadata, cancellationToken);

            if (info is null || info.ExpiresAt <= now)
            {
                TryDelete(metadata);
                TryDelete(Path.ChangeExtension(metadata, ".bin"));
                deleted++;
            }
        }

        foreach (var content in Directory.EnumerateFiles(_root, "*.bin"))
        {
            if (!File.Exists(Path.ChangeExtension(content, ".json"))
                && File.GetLastWriteTimeUtc(content) < now - OrphanAge)
            {
                TryDelete(content);
            }
        }

        foreach (var temp in Directory.EnumerateFiles(_root, "*.tmp"))
        {
            if (File.GetLastWriteTimeUtc(temp) < now - OrphanAge)
            {
                TryDelete(temp);
            }
        }

        return deleted;
    }

    private string ContentPath(Guid id) => Path.Combine(_root, $"{id:N}.bin");

    private string MetadataPath(Guid id) => Path.Combine(_root, $"{id:N}.json");

    private static async Task WriteAtomicAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";

        await File.WriteAllBytesAsync(temp, content, cancellationToken);
        File.Move(temp, path, overwrite: true);
    }

    private static async Task<StoredFile?> ReadMetadataAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = File.OpenRead(path);

            return await JsonSerializer.DeserializeAsync<StoredFile>(stream, Json, cancellationToken);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or JsonException)
        {
            return null;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // En uso (descarga en curso en otros sistemas); se reintenta en la siguiente limpieza.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
