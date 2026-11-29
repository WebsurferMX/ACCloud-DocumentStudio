namespace ACCloud.DocumentStudio.Persistence;

/// <summary>
/// Archivo generado (output=url o trabajo asíncrono), guardado en PostgreSQL para
/// que cualquier instancia lo pueda servir. Se borra al vencer su URL.
/// </summary>
public sealed class GeneratedFileRecord
{
    public Guid Id { get; set; }

    public string FileName { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public long Size { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime ExpiresAt { get; set; }

    public byte[] Content { get; set; } = [];
}
