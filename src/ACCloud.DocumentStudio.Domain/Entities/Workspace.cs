using ACCloud.DocumentStudio.Domain.Enums;
using ACCloud.DocumentStudio.Domain.Exceptions;

namespace ACCloud.DocumentStudio.Domain.Entities;

/// <summary>
/// Cliente de la plataforma (multi-tenant). Plantillas, trabajos y API keys
/// pertenecen a un workspace y no se ven desde otro.
/// </summary>
public sealed class Workspace
{
    public const int MaxNameLength = 200;

    /// <summary>Workspace al que la migración de la Fase 4 asignó los datos existentes.</summary>
    public static readonly Guid DefaultId = new("00000000-0000-0000-0000-000000000001");

    private Workspace()
    {
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public WorkspaceStatus Status { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime UpdatedAt { get; private set; }

    public bool IsActive => Status == WorkspaceStatus.Active;

    public static Workspace Create(string name, DateTime now)
    {
        var workspace = new Workspace
        {
            Id = Guid.NewGuid(),
            Status = WorkspaceStatus.Active,
            CreatedAt = now
        };

        workspace.Rename(name, now);

        return workspace;
    }

    public void Rename(string name, DateTime now)
    {
        name = name?.Trim() ?? string.Empty;

        if (name.Length == 0)
        {
            throw new DomainValidationException("El nombre del workspace es obligatorio.");
        }

        if (name.Length > MaxNameLength)
        {
            throw new DomainValidationException($"El nombre no puede tener más de {MaxNameLength} caracteres.");
        }

        Name = name;
        UpdatedAt = now;
    }

    public void Suspend(DateTime now)
    {
        Status = WorkspaceStatus.Suspended;
        UpdatedAt = now;
    }

    public void Activate(DateTime now)
    {
        Status = WorkspaceStatus.Active;
        UpdatedAt = now;
    }
}
