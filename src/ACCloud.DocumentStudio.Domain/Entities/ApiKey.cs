using ACCloud.DocumentStudio.Domain.Exceptions;

namespace ACCloud.DocumentStudio.Domain.Entities;

/// <summary>
/// Credencial de un workspace. Solo se guarda el hash del secreto; la key
/// completa se muestra una vez, al crearla.
/// </summary>
public sealed class ApiKey
{
    public const int MaxNameLength = 100;
    public const int PrefixLength = 12;

    /// <summary>LastUsedAt se actualiza como máximo con esta frecuencia, para no escribir en cada petición.</summary>
    public static readonly TimeSpan LastUsedResolution = TimeSpan.FromMinutes(5);

    private ApiKey()
    {
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    /// <summary>Parte pública de la key; sirve para buscarla y para mostrarla.</summary>
    public string Prefix { get; private set; } = string.Empty;

    /// <summary>SHA-256 de la key completa.</summary>
    public byte[] SecretHash { get; private set; } = [];

    public DateTime CreatedAt { get; private set; }

    public DateTime? LastUsedAt { get; private set; }

    public DateTime? RevokedAt { get; private set; }

    public bool IsRevoked => RevokedAt is not null;

    public static ApiKey Create(Guid workspaceId, string name, string prefix, byte[] secretHash, DateTime now)
    {
        name = name?.Trim() ?? string.Empty;

        if (name.Length == 0)
        {
            throw new DomainValidationException("El nombre de la API key es obligatorio.");
        }

        if (name.Length > MaxNameLength)
        {
            throw new DomainValidationException($"El nombre de la API key no puede tener más de {MaxNameLength} caracteres.");
        }

        if (prefix.Length != PrefixLength || secretHash.Length != 32)
        {
            throw new ArgumentException("Prefijo o hash con formato inválido.");
        }

        return new ApiKey
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            Name = name,
            Prefix = prefix,
            SecretHash = secretHash,
            CreatedAt = now
        };
    }

    public void Revoke(DateTime now)
    {
        RevokedAt ??= now;
    }

    /// <summary>Registra el uso. Devuelve true si cambió (hay que guardar).</summary>
    public bool Touch(DateTime now)
    {
        if (LastUsedAt is { } last && now - last < LastUsedResolution)
        {
            return false;
        }

        LastUsedAt = now;
        return true;
    }
}
