namespace ACCloud.DocumentStudio.Contracts.Accounts;

/// <summary>GET /api/v1/account y respuestas de administración.</summary>
public sealed class WorkspaceResponse
{
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    /// <summary>Active | Suspended</summary>
    public string Status { get; init; } = string.Empty;

    public DateTime CreatedAt { get; init; }

    public DateTime UpdatedAt { get; init; }
}

public sealed class ApiKeyResponse
{
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    /// <summary>Inicio de la key, para reconocerla (dsk_xxxxxxxxxxxx_…).</summary>
    public string Display { get; init; } = string.Empty;

    public DateTime CreatedAt { get; init; }

    public DateTime? LastUsedAt { get; init; }

    public DateTime? RevokedAt { get; init; }
}

/// <summary>La key completa solo se devuelve aquí, al crearla o regenerarla.</summary>
public sealed class CreatedApiKeyResponse
{
    public ApiKeyResponse ApiKey { get; init; } = new();

    public string Key { get; init; } = string.Empty;
}

public sealed class CreateApiKeyRequest
{
    public string Name { get; set; } = string.Empty;
}

public sealed class CreateWorkspaceRequest
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Nombre de la primera API key; por defecto "Principal".</summary>
    public string? ApiKeyName { get; set; }
}

public sealed class UpdateWorkspaceRequest
{
    public string? Name { get; set; }

    /// <summary>Active | Suspended</summary>
    public string? Status { get; set; }
}

public sealed class CreatedWorkspaceResponse
{
    public WorkspaceResponse Workspace { get; init; } = new();

    public CreatedApiKeyResponse ApiKey { get; init; } = new();
}
